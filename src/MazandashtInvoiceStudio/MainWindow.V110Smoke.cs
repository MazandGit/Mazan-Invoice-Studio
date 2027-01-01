using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        [DataContract]
        private sealed class SmokeWeighbridgePayloadField
        {
            [DataMember(Name="key",Order=1)] public string Key {get;set;}
            [DataMember(Name="value",Order=2)] public string Value {get;set;}
        }
        private static Dictionary<string,string> ReadWeighbridgePayload(string json)
        {
            var serializer=new DataContractJsonSerializer(typeof(List<SmokeWeighbridgePayloadField>));
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json??"")))
            {
                var fields=serializer.ReadObject(stream) as List<SmokeWeighbridgePayloadField>;
                if(fields==null)throw new InvalidDataException("Smoke could not decode the stored weighbridge payload.");
                return fields.ToDictionary(field=>field.Key,field=>field.Value,StringComparer.Ordinal);
            }
        }
        private static void WaitForImport(Func<bool> done, Func<string> diagnostics=null, int timeoutSeconds=20)
        {
            var deadline=DateTime.UtcNow.AddSeconds(timeoutSeconds);var dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
            while(!done()&&!dispatcher.HasShutdownStarted&&DateTime.UtcNow<deadline){Pump();System.Threading.Thread.Sleep(10);}
            if(!dispatcher.HasShutdownStarted)Pump();
            if(!done())throw new InvalidOperationException("Import UI did not finish its asynchronous operation."+(diagnostics==null?"":" State: "+diagnostics()));
        }
        internal void RunV110Smoke()
        {
            string previous=Database.GetSetting("AnimationLevel","1");
            try
            {
                Database.SetSetting("AnimationLevel","0");
                double workspaceWidth=InvoiceScroll.ActualWidth;
                SettingsNavButton.Focus();Pump();
                var navigationStyle=(Style)FindResource("NavigationRailButton");
                if(NavigationRail.ActualWidth!=72||SettingsNavButton.ActualWidth!=56||InvoiceScroll.ActualWidth!=workspaceWidth||
                    SettingsNavButton.ToolTip==null||!navigationStyle.Triggers.OfType<Trigger>().Any(trigger=>trigger.Property==UIElement.IsMouseOverProperty&&
                        trigger.Setters.OfType<Setter>().Any(setter=>setter.Property==UIElement.EffectProperty)))
                    throw new InvalidOperationException("Navigation must stay compact, preserve the workspace and expose a static hover highlight with a native tooltip.");
                var image=new RenderTargetBitmap(56,54,96,96,PixelFormats.Pbgra32);image.Render(SettingsNavButton);
                using(var output=File.Create(Path.Combine(Database.DataDirectory,"v110-navigation-rail.png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));png.Save(output);}
                SettingsNavButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(!(InlineContent.Content is TabControl hub)||hub.SelectedIndex!=0)throw new InvalidOperationException("Direct navigation rail activation did not route to the base-data hub.");
                hub.SelectedIndex=4;Pump();
                var transfer=((TabItem)hub.Items[4]).Content as TabControl;
                if(transfer==null||transfer.Items.Count!=4)throw new InvalidOperationException("Import workspace must separate basic data, invoice/payment import and multi-ledger import.");
                transfer.SelectedIndex=2;Pump();
                var multiLedger=((TabItem)transfer.Items[2]).Content as DockPanel;
                var ledgerContent=multiLedger?.Children.OfType<ContentControl>().SingleOrDefault();
                var weighbridgeImport=ledgerContent?.Content as DockPanel;
                var destination=multiLedger?.Children.OfType<StackPanel>().SingleOrDefault()?.Children.OfType<WrapPanel>().SingleOrDefault()?.Children.OfType<ComboBox>().SingleOrDefault();
                if(multiLedger==null||weighbridgeImport==null||destination==null)throw new InvalidOperationException("Multi-sheet ledger importer did not open its default weighbridge destination.");
                destination.SelectedIndex=1;Pump();
                var bankLauncher=ledgerContent.Content as StackPanel;
                if(bankLauncher?.Children.OfType<Button>().SingleOrDefault(button=>button.Name=="OpenBankLedgerImportButton")==null)
                    throw new InvalidOperationException("The multi-sheet importer did not route to the independent bank-ledger importer.");
                destination.SelectedIndex=0;Pump();
                transfer.SelectedIndex=3;Pump();
                var weighbridgeTabs=((TabItem)transfer.Items[3]).Content as TabControl;
                if(weighbridgeTabs==null||weighbridgeTabs.Items.Count!=2)throw new InvalidOperationException("Weighbridge operational ledger and contract tabs are missing.");
                var weighbridgeContract=((TabItem)weighbridgeTabs.Items[0]).Content as StackPanel;
                var weighbridgeTemplate=weighbridgeContract?.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).SingleOrDefault(b=>b.Name=="WeighbridgeTemplateButton");
                var weighbridgeCatalog=weighbridgeContract?.Children.OfType<DataGrid>().SingleOrDefault(g=>g.Name=="WeighbridgeColumnCatalogGrid");
                if(weighbridgeTemplate==null||weighbridgeCatalog==null||!weighbridgeCatalog.ItemsSource.Cast<MazandashtInvoiceStudio.Services.WeighbridgeColumnDefinition>().Any(d=>d.Key=="WEIGH.RECORD_ID"))
                    throw new InvalidOperationException("Weighbridge column catalog or template export is missing.");
                string templateFixture=Path.Combine(Database.DataDirectory,"ui-weighbridge-template.xlsx"),previousIssuer=Database.GetSetting("IssuerName","مازندشت"),previousAddress=Database.GetSetting("IssuerAddress","");
                try
                {
                    Database.SetSetting("IssuerName","شرکت آزمایشی تنظیم‌شده");Database.SetSetting("IssuerAddress","نشانی آزمایشی تنظیم‌شده");
                    WeighbridgeTemplate.Export(templateFixture,CurrentWeighbridgeCompanyProfile());
                    using(var workbook=new ClosedXML.Excel.XLWorkbook(templateFixture))
                    {
                        var company=workbook.Worksheet("شرکت عامل");
                        if(!workbook.Worksheets.Select(sheet=>sheet.Name).SequenceEqual(WeighbridgeTemplate.SheetNames)||
                            company.Cell(2,3).GetString()!="شرکت آزمایشی تنظیم‌شده"||company.Cell(5,3).GetString()!="نشانی آزمایشی تنظیم‌شده")
                            throw new InvalidOperationException("The five-sheet weighbridge template did not export the current editable issuer settings.");
                    }
                }
                finally{Database.SetSetting("IssuerName",previousIssuer);Database.SetSetting("IssuerAddress",previousAddress);}
                var importTop=weighbridgeImport?.Children.OfType<StackPanel>().SingleOrDefault();
                var importButtons=importTop?.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).ToArray()??Array.Empty<Button>();
                var importOpen=importButtons.SingleOrDefault(b=>b.Name=="WeighbridgeImportOpenButton");
                var buildWeighbridge=importButtons.SingleOrDefault(b=>b.Name=="WeighbridgeImportPreviewButton");
                var validateWeighbridge=importButtons.SingleOrDefault(b=>b.Name=="WeighbridgeImportValidateButton");
                var stageWeighbridge=importButtons.SingleOrDefault(b=>b.Name=="WeighbridgeImportStageSheetButton");
                var commitWeighbridge=importButtons.SingleOrDefault(b=>b.Name=="WeighbridgeImportCommitButton");
                var weighbridgeGrid=weighbridgeImport?.Children.OfType<DataGrid>().SingleOrDefault(g=>g.Name=="WeighbridgeImportPreviewGrid");
                if(importOpen==null||buildWeighbridge==null||validateWeighbridge==null||stageWeighbridge==null||commitWeighbridge==null||weighbridgeGrid==null||commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("Weighbridge Excel wizard controls, sheet queue or initial validation guard are missing.");
                string weighFixture=Path.Combine(Database.DataDirectory,"ui-weighbridge-import.xlsx"),weighDate=MazandashtInvoiceStudio.Core.JalaliDate.Format(DateTime.Today);
                using(var workbook=new ClosedXML.Excel.XLWorkbook())
                {
                    var rows=workbook.Worksheets.Add("Baskol");
                    string[] headers={"Date","Time","Operation","Account Code","Account Name","Citrus Type","Basket Count","Scale Weight","Notes","Driver"};
                    string[] first={weighDate,"08:30","purchase","C001","نمونه","پرتقال","3","100.125001","",""};
                    string[] second={first[0],first[1],first[2],first[3],first[4],first[5],first[6],first[7],"شرح پیوست","راننده ب"};
                    for(int column=0;column<headers.Length;column++){rows.Cell(1,column+1).Value=headers[column];rows.Cell(2,column+1).Value=first[column];rows.Cell(3,column+1).Value=second[column];}
                    workbook.SaveAs(weighFixture);
                }
                App.SetSmokeProgress("v1.1: start weighbridge table read");
                var weighReader=(Func<string,System.Threading.Tasks.Task>)weighbridgeImport.Tag;var weighReading=weighReader(weighFixture);
                WaitForImport(()=>weighReading.IsCompleted,
                    ()=>"Weighbridge read task="+weighReading.Status+"; dispatcher shutdown="+weighbridgeImport.Dispatcher.HasShutdownStarted+
                        "; panel enabled="+weighbridgeImport.IsEnabled+
                        "; messages="+string.Join(" | ",importTop.Children.OfType<TextBlock>().Select(text=>text.Text)),60);
                var weighReadMessage=importTop.Children.OfType<TextBlock>().LastOrDefault();
                string weighReadStatus=string.Join(" | ",importTop.Children.OfType<TextBlock>().Select(text=>text.Text))+
                    "; Details="+Convert.ToString(weighReadMessage?.Tag);
                App.SetSmokeProgress("v1.1: weighbridge table read completed");
                if(weighReading.IsFaulted)throw weighReading.Exception;
                App.SetSmokeProgress("v1.1: building first weighbridge preview");
                buildWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                App.SetSmokeProgress("v1.1: first weighbridge preview built; checking duplicate detection");
                var weighPlan=weighbridgeGrid.Tag as WeighbridgeImportPlan;
                if(weighPlan==null||weighPlan.Preview.Rows.Count!=2||!weighPlan.HasErrors||weighPlan.DuplicateRows!=1||commitWeighbridge.IsEnabled)
                {
                    string details=weighPlan==null?"plan missing; grid tag="+Convert.ToString(weighbridgeGrid.Tag):
                        "Rows="+weighPlan.Preview.Rows.Count+"; HasErrors="+weighPlan.HasErrors+"; DuplicateRows="+weighPlan.DuplicateRows+
                        "; ErrorRows="+weighPlan.ErrorRows+"; ValidRows="+weighPlan.ValidRows+"; CanCommit="+weighPlan.CanCommit+
                        "; GlobalErrors="+string.Join(" | ",weighPlan.GlobalErrors)+
                        "; RowIssues="+string.Join(" | ",weighPlan.Preview.Rows.Cast<System.Data.DataRow>().Select(row=>Convert.ToString(row[WeighbridgeImportWizard.StatusColumn])+": "+Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])));
                    details+="; ReadStatus="+weighReadStatus+"; CommitEnabled="+commitWeighbridge.IsEnabled+"; StageEnabled="+stageWeighbridge.IsEnabled+
                        "; ValidateEnabled="+validateWeighbridge.IsEnabled+"; Messages="+
                        string.Join(" | ",importTop.Children.OfType<TextBlock>().Select(text=>text.Text));
                    throw new InvalidOperationException("Weighbridge wizard failed to map, preview or block an unresolved date/time duplicate. "+details);
                }
                App.SetSmokeProgress("v1.1: first weighbridge duplicate checks passed; applying merge action");
                weighPlan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.MergeDuplicateAction;
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                App.SetSmokeProgress("v1.1: duplicate merge validation returned; checking resolved preview");
                var resolvedPlan=weighbridgeGrid.Tag as WeighbridgeImportPlan;
                if(resolvedPlan==null||resolvedPlan.HasErrors||resolvedPlan.MergedRows!=1||resolvedPlan.ValidRows!=1||!resolvedPlan.CanCommit||
                    resolvedPlan.PersistenceOperations.Count!=1||!stageWeighbridge.IsEnabled)
                {
                    string details=resolvedPlan==null?"plan missing":
                        "HasErrors="+resolvedPlan.HasErrors+"; ValidRows="+resolvedPlan.ValidRows+"; ErrorRows="+resolvedPlan.ErrorRows+
                        "; DuplicateRows="+resolvedPlan.DuplicateRows+"; MergedRows="+resolvedPlan.MergedRows+"; CanCommit="+resolvedPlan.CanCommit+
                        "; StageEnabled="+stageWeighbridge.IsEnabled+"; CommitEnabled="+commitWeighbridge.IsEnabled+
                        "; DatabaseDuplicateRows="+resolvedPlan.DatabaseDuplicateRows+"; DatabaseErrorRows="+resolvedPlan.DatabaseErrorRows+
                        "; GlobalErrors="+string.Join(" | ",resolvedPlan.GlobalErrors)+
                        "; Rows="+string.Join(" | ",resolvedPlan.Preview.Rows.Cast<System.Data.DataRow>().Select(row=>Convert.ToString(row[WeighbridgeImportWizard.StatusColumn])+": "+Convert.ToString(row[WeighbridgeImportWizard.IssuesColumn])));
                    throw new InvalidOperationException("Weighbridge duplicate merge did not validate or enable staging in the reviewed import queue. "+details);
                }
                string stagedImportRecordId=resolvedPlan.PersistenceOperations[0].RecordId;
                stageWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(importTop.Children.OfType<ListBox>().SingleOrDefault(list=>list.Name=="WeighbridgeImportStagedSheets")?.Items.Count!=1)
                    throw new InvalidOperationException("A validated weighbridge sheet could not be staged in the multi-sheet queue.");
                buildWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan queuedWeighPlan)||queuedWeighPlan.Preview.Rows.Count!=2||!queuedWeighPlan.HasErrors||queuedWeighPlan.DuplicateRows!=1)
                    throw new InvalidOperationException("Rebuilding the weighbridge preview after staging lost the current source rows.");
                var grossColumn=weighbridgeGrid.Columns.SingleOrDefault(column=>Convert.ToString(column.Header)=="وزن باسکول (kg)");
                if(grossColumn==null||grossColumn.IsReadOnly)
                {
                    string columns=string.Join("; ",weighbridgeGrid.Columns.Select(column=>Convert.ToString(column.Header)+"="+column.IsReadOnly+" ("+column.GetType().Name+")"));
                    throw new InvalidOperationException("Weighbridge preview is not editable for source corrections. GridReadOnly="+weighbridgeGrid.IsReadOnly+"; ItemsSource="+weighbridgeGrid.ItemsSource?.GetType().FullName+"; GrossFound="+(grossColumn!=null)+"; columns="+columns);
                }
                queuedWeighPlan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.MergeDuplicateAction;
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan revalidatedPlan)||revalidatedPlan.HasErrors||revalidatedPlan.MergedRows!=1||revalidatedPlan.ValidRows!=1||!revalidatedPlan.CanCommit)
                    throw new InvalidOperationException("Weighbridge duplicate merge could not be validated again after staging.");
                SaveWorkspaceImage("v140-weighbridge-import-preview.png");

                Func<string,long> countRows=table=>
                {
                    using(var connection=Database.Open())using(var command=connection.CreateCommand())
                    {command.CommandText="SELECT COUNT(*) FROM "+table;return Convert.ToInt64(command.ExecuteScalar(),System.Globalization.CultureInfo.InvariantCulture);}
                };
                long invoicesBefore=countRows("Invoices"),invoiceLinesBefore=countRows("InvoiceLines"),paymentsBefore=countRows("Payments"),accountsBefore=countRows("Customers"),financeKeysBefore=countRows("FinancialImportKeys"),invoiceHistoryBefore=countRows("InvoiceHistory");
                long weighbridgeRowsBefore=countRows("WeighbridgeRows"),operationEventsBefore=countRows("OperationEvents"),operationEventIdBefore;
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {command.CommandText="SELECT COALESCE(MAX(EventID),0) FROM OperationEvents";operationEventIdBefore=Convert.ToInt64(command.ExecuteScalar(),System.Globalization.CultureInfo.InvariantCulture);}
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {command.CommandText=@"CREATE TRIGGER FailWeighbridgeEvent BEFORE INSERT ON OperationEvents WHEN NEW.Module='Weighbridge' BEGIN SELECT RAISE(ABORT,'weighbridge atomicity fixture'); END";command.ExecuteNonQuery();}
                commitWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsEnabled);Pump();
                var stagedQueue=importTop.Children.OfType<ListBox>().SingleOrDefault(list=>list.Name=="WeighbridgeImportStagedSheets");
                long rowsAfterFailedCommit=countRows("WeighbridgeRows"),eventsAfterFailedCommit=countRows("OperationEvents");
                int stagedCountAfterFailure=stagedQueue?.Items.Count??-1;
                string failedCommitStatus=string.Join(" | ",importTop.Children.OfType<TextBlock>().Select(text=>text.Text));
                if(rowsAfterFailedCommit!=weighbridgeRowsBefore||eventsAfterFailedCommit!=operationEventsBefore||stagedCountAfterFailure!=1||!commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("A failed event_log write did not roll back the associated weighbridge row or keep the staged sheet ready for retry. Rows="+
                        weighbridgeRowsBefore+"->"+rowsAfterFailedCommit+"; OperationEvents="+operationEventsBefore+"->"+eventsAfterFailedCommit+
                        "; Staged="+stagedCountAfterFailure+"; CommitEnabled="+commitWeighbridge.IsEnabled+"; ImportEnabled="+weighbridgeImport.IsEnabled+
                        "; Message="+failedCommitStatus);
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {command.CommandText="DROP TRIGGER FailWeighbridgeEvent";command.ExecuteNonQuery();}
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan retryPlan)||!retryPlan.CanCommit||!commitWeighbridge.IsEnabled||retryPlan.PersistenceOperations.Count!=1)
                    throw new InvalidOperationException("The valid weighbridge import could not be retried after a rolled-back event write.");
                commitWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsEnabled);Pump();
                if(commitWeighbridge.IsEnabled||countRows("WeighbridgeRows")!=weighbridgeRowsBefore+1||countRows("OperationEvents")!=operationEventsBefore+1)
                    throw new InvalidOperationException("Weighbridge row and operation history were not committed together.");
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {
                    command.CommandText="SELECT GrossWeightExact,BasketCountExact,WorkflowStatus,InvoiceUid,PayloadJson,PayloadHash FROM WeighbridgeRows WHERE RecordID=@record";
                    command.Parameters.AddWithValue("@record",stagedImportRecordId);
                    using(var rowReader=command.ExecuteReader())
                    {
                        if(!rowReader.Read()||rowReader.GetString(0)!="100.125001"||rowReader.GetString(1)!="3"||rowReader.GetString(2)!="محاسبه نشده"||!rowReader.IsDBNull(3)||rowReader.GetString(5).Length!=64)
                            throw new InvalidOperationException("Persisted weighbridge values, exact decimals, extra fields or initial status were incorrect.");
                        var storedPayload=ReadWeighbridgePayload(rowReader.GetString(4));
                        if(!storedPayload.ContainsKey("WEIGH.DRIVER_NAME")||storedPayload["WEIGH.DRIVER_NAME"]!="راننده ب")
                            throw new InvalidOperationException("The optional weighbridge driver field was not persisted exactly.");
                    }
                    command.Parameters.Clear();
                    command.CommandText="SELECT EventType,Module,BeforeHash,AfterHash FROM OperationEvents WHERE EventID>@before ORDER BY EventID LIMIT 1";
                    command.Parameters.AddWithValue("@before",operationEventIdBefore);
                    using(var createEventReader=command.ExecuteReader())
                        if(!createEventReader.Read()||createEventReader.GetString(0)!="WEIGH_IMPORT_CREATE"||createEventReader.GetString(1)!="Weighbridge"||!createEventReader.IsDBNull(2)||createEventReader.IsDBNull(3))
                            throw new InvalidOperationException("Weighbridge event_log record or before/after hashes were not saved.");
                }
                if(countRows("Invoices")!=invoicesBefore||countRows("InvoiceLines")!=invoiceLinesBefore||countRows("Payments")!=paymentsBefore||countRows("Customers")!=accountsBefore||countRows("FinancialImportKeys")!=financeKeysBefore||countRows("InvoiceHistory")!=invoiceHistoryBefore)
                    throw new InvalidOperationException("Weighbridge import changed financial, account or invoice history tables.");

                string mergeFixture=Path.Combine(Database.DataDirectory,"ui-weighbridge-database-merge.xlsx");
                using(var workbook=new ClosedXML.Excel.XLWorkbook())
                {
                    var rows=workbook.Worksheets.Add("Baskol");
                    string[] headers={"Date","Time","Operation","Account Code","Account Name","Citrus Type","Basket Count","Scale Weight","Notes","Carrier"};
                    string[] values={weighDate,"08:30","purchase","C001","نمونه","پرتقال","3","100.125001","","باربری الف"};
                    for(int column=0;column<headers.Length;column++){rows.Cell(1,column+1).Value=headers[column];rows.Cell(2,column+1).Value=values[column];}
                    workbook.SaveAs(mergeFixture);
                }
                var mergeRead=weighReader(mergeFixture);WaitForImport(()=>mergeRead.IsCompleted);if(mergeRead.IsFaulted)throw mergeRead.Exception;
                buildWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan dbMergePreview)||dbMergePreview.DatabaseDuplicateRows!=1||!dbMergePreview.HasErrors)
                    throw new InvalidOperationException("The database merge fixture did not surface a date/time match.");
                string dbDetails=Convert.ToString(dbMergePreview.Preview.Rows[0][WeighbridgeImportWizard.DatabaseMatchColumn]);
                if(!dbDetails.Contains("عملیات: خرید")||!dbDetails.Contains("حساب: نمونه [C001]")||!dbDetails.Contains("محصول: پرتقال")||!dbDetails.Contains("وزن: 100.125001"))
                    throw new InvalidOperationException("Database duplicate preview did not display the stored operation, account, product and exact weight beside the incoming values. Actual match details: "+dbDetails);
                dbMergePreview.Preview.Rows[0][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.MergeDuplicateAction;
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan dbMergePlan)||dbMergePlan.HasErrors||dbMergePlan.DatabaseMergedRows!=1||!dbMergePlan.CanCommit)
                    throw new InvalidOperationException("Compatible database merge did not validate.");
                stageWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(stagedQueue?.Items.Count!=1||!commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("Validated database merge was not added to the commit queue.");
                commitWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsEnabled);Pump();
                if(countRows("WeighbridgeRows")!=weighbridgeRowsBefore+1||countRows("OperationEvents")!=operationEventsBefore+2)
                    throw new InvalidOperationException("Database merge created a second weighbridge record or failed to log the merge.");
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {
                    command.CommandText="SELECT PayloadJson FROM WeighbridgeRows WHERE RecordID=@record";
                    command.Parameters.AddWithValue("@record",stagedImportRecordId);
                    string payloadJson=Convert.ToString(command.ExecuteScalar(),System.Globalization.CultureInfo.InvariantCulture);
                    var payload=ReadWeighbridgePayload(payloadJson);
                    if(!payload.ContainsKey("EXTRA:Carrier")||payload["EXTRA:Carrier"]!="باربری الف"||
                        !payload.ContainsKey("WEIGH.DRIVER_NAME")||payload["WEIGH.DRIVER_NAME"]!="راننده ب")
                        throw new InvalidOperationException("Database merge did not add the carrier field while retaining the mapped driver name.");
                    command.Parameters.Clear();
                    command.CommandText="SELECT EventType,BeforeHash,AfterHash FROM OperationEvents WHERE EventID>@before ORDER BY EventID";
                    command.Parameters.AddWithValue("@before",operationEventIdBefore);
                    using(var mergeEventReader=command.ExecuteReader())
                    {
                        if(!mergeEventReader.Read()||mergeEventReader.GetString(0)!="WEIGH_IMPORT_CREATE"||!mergeEventReader.IsDBNull(1)||mergeEventReader.IsDBNull(2)||
                            !mergeEventReader.Read()||mergeEventReader.GetString(0)!="WEIGH_IMPORT_MERGE"||mergeEventReader.IsDBNull(1)||mergeEventReader.IsDBNull(2)||mergeEventReader.GetString(1)==mergeEventReader.GetString(2))
                            throw new InvalidOperationException("Database merge operation hashes were not recorded correctly.");
                    }
                }

                string replaceFixture=Path.Combine(Database.DataDirectory,"ui-weighbridge-database-replace.xlsx");
                using(var workbook=new ClosedXML.Excel.XLWorkbook())
                {
                    var rows=workbook.Worksheets.Add("Baskol");
                    string[] headers={"Date","Time","Operation","Account Code","Account Name","Citrus Type","Basket Count","Scale Weight","Notes","Carrier"};
                    string[] values={weighDate,"08:30","purchase","C001","نمونه","پرتقال","3","100.125001","شرح جایگزینی صریح","باربری ب"};
                    for(int column=0;column<headers.Length;column++){rows.Cell(1,column+1).Value=headers[column];rows.Cell(2,column+1).Value=values[column];}
                    workbook.SaveAs(replaceFixture);
                }
                var replaceRead=weighReader(replaceFixture);WaitForImport(()=>replaceRead.IsCompleted);if(replaceRead.IsFaulted)throw replaceRead.Exception;
                buildWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                var replacePreview=weighbridgeGrid.Tag as WeighbridgeImportPlan;
                if(replacePreview==null||replacePreview.DatabaseDuplicateRows!=1||!replacePreview.HasErrors)throw new InvalidOperationException("Database replacement fixture did not require explicit confirmation.");
                replacePreview.Preview.Rows[0][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.ReplaceDuplicateAction;
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan replacePlan)||replacePlan.HasErrors||replacePlan.DatabaseReplacedRows!=1||!replacePlan.CanCommit)
                    throw new InvalidOperationException("Explicit database replacement did not validate.");
                stageWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(stagedQueue?.Items.Count!=1||!commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("Validated database replacement was not added to the commit queue.");
                commitWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsEnabled);Pump();
                if(countRows("WeighbridgeRows")!=weighbridgeRowsBefore+1||countRows("OperationEvents")!=operationEventsBefore+3)
                    throw new InvalidOperationException("Database replacement created a duplicate or failed to record an operation event.");
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {
                    command.CommandText="SELECT PayloadJson FROM WeighbridgeRows WHERE RecordID=@record";
                    command.Parameters.AddWithValue("@record",stagedImportRecordId);
                    string payloadJson=Convert.ToString(command.ExecuteScalar(),System.Globalization.CultureInfo.InvariantCulture);
                    var payload=ReadWeighbridgePayload(payloadJson);
                    if(payload["WEIGH.DESCRIPTION"]!="شرح جایگزینی صریح"||payload["EXTRA:Carrier"]!="باربری ب"||payload.ContainsKey("WEIGH.DRIVER_NAME"))
                        throw new InvalidOperationException("Explicit replacement did not replace the complete imported payload.");
                    command.Parameters.Clear();
                    command.CommandText="SELECT EventType,Warning,BeforeHash,AfterHash FROM OperationEvents WHERE EventID>@before ORDER BY EventID DESC LIMIT 1";
                    command.Parameters.AddWithValue("@before",operationEventIdBefore);
                    using(var replaceEventReader=command.ExecuteReader())
                        if(!replaceEventReader.Read()||replaceEventReader.GetString(0)!="WEIGH_IMPORT_REPLACE"||replaceEventReader.IsDBNull(1)||replaceEventReader.GetString(1).Length==0||replaceEventReader.IsDBNull(2)||replaceEventReader.IsDBNull(3)||replaceEventReader.GetString(2)==replaceEventReader.GetString(3))
                            throw new InvalidOperationException("Database replacement event or warning was not preserved.");
                }

                var reRead=weighReader(weighFixture);WaitForImport(()=>reRead.IsCompleted);if(reRead.IsFaulted)throw reRead.Exception;
                buildWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan dbDuplicatePlan)||dbDuplicatePlan.DatabaseDuplicateRows!=1||!dbDuplicatePlan.HasErrors||commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("The wizard did not detect a stored row by date + time and require a resolution.");
                dbDuplicatePlan.Preview.Rows[0][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.RejectDuplicateAction;
                dbDuplicatePlan.Preview.Rows[1][WeighbridgeImportWizard.DuplicateActionColumn]=WeighbridgeImportWizard.MergeDuplicateAction;
                validateWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsHitTestVisible);Pump();
                if(!(weighbridgeGrid.Tag is WeighbridgeImportPlan rejectPlan)||rejectPlan.HasErrors||rejectPlan.DatabaseRejectedRows!=1||rejectPlan.DatabaseAddedRows!=0||!rejectPlan.CanCommit)
                    throw new InvalidOperationException("Explicitly rejecting a duplicate database row did not produce a valid audited operation.");
                stageWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(stagedQueue?.Items.Count!=1||!commitWeighbridge.IsEnabled)
                    throw new InvalidOperationException("Validated duplicate rejection was not added to the commit queue.");
                SaveWorkspaceImage("v140-weighbridge-import-preview.png");
                commitWeighbridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>weighbridgeImport.IsEnabled);Pump();
                if(countRows("WeighbridgeRows")!=weighbridgeRowsBefore+1||countRows("OperationEvents")!=operationEventsBefore+4)
                    throw new InvalidOperationException("Rejecting a stored duplicate changed the weighbridge row or failed to log the user choice.");
                using(var connection=Database.Open())using(var command=connection.CreateCommand())
                {
                    command.CommandText="SELECT EventType,BeforeHash,AfterHash FROM OperationEvents WHERE EventID>@before ORDER BY EventID DESC LIMIT 1";
                    command.Parameters.AddWithValue("@before",operationEventIdBefore);
                    using(var rejectEventReader=command.ExecuteReader())
                        if(!rejectEventReader.Read()||rejectEventReader.GetString(0)!="WEIGH_IMPORT_REJECT"||rejectEventReader.IsDBNull(1)||rejectEventReader.IsDBNull(2)||rejectEventReader.GetString(1)!=rejectEventReader.GetString(2))
                            throw new InvalidOperationException("Rejected duplicate did not preserve an unchanged before/after hash.");
                }
                if(countRows("Invoices")!=invoicesBefore||countRows("InvoiceLines")!=invoiceLinesBefore||countRows("Payments")!=paymentsBefore||countRows("Customers")!=accountsBefore||countRows("FinancialImportKeys")!=financeKeysBefore||countRows("InvoiceHistory")!=invoiceHistoryBefore)
                    throw new InvalidOperationException("Database duplicate resolution changed financial, account or invoice history tables.");
                RunWeighbridgeLedgerSmoke(weighbridgeTabs,countRows,invoicesBefore,invoiceLinesBefore,paymentsBefore,accountsBefore,financeKeysBefore,invoiceHistoryBefore);
                transfer.SelectedIndex=1;Pump();
                var finance=((TabItem)transfer.Items[1]).Content as StackPanel;
                var schema=finance?.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="FinancialImportGroup");
                if(schema==null||schema.Items.Count!=3||!finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Any(b=>b.Name=="StageFinancialImportButton"))throw new InvalidOperationException("Financial schemas or explicit staging are missing.");
                string fixture=Path.Combine(Database.DataDirectory,"ui-import-110.xlsx");
                var account=customers.First();var product=Catalog.Products().First();
                using(var workbook=new ClosedXML.Excel.XLWorkbook())
                {
                    var lines=workbook.Worksheets.Add("بارنامه دلخواه");string[] headers={"InvoiceNumber","IssueDate","CustomerCode","ProductName","GrossWeight","BasketCount","Price","Discount","TaxPercent"};
                    string[] values={"UI-FI-110",DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),account.Code,product.Name,"100.125","1","1000.25","10.50","0"};
                    for(int i=0;i<headers.Length;i++){lines.Cell(1,i+1).Value=headers[i];lines.Cell(2,i+1).Value=values[i];}
                    var secondInvoice=workbook.Worksheets.Add("بارنامه دوم");string[] secondValues={"UI-FI-111",values[1],account.Code,product.Name,"80.25","2","500.75","0","0"};
                    for(int i=0;i<headers.Length;i++){secondInvoice.Cell(1,i+1).Value=headers[i];secondInvoice.Cell(2,i+1).Value=secondValues[i];}
                    var payments=workbook.Worksheets.Add("واریزهای دلخواه");string[] payHeaders={"ExternalKey","InvoiceNumber","Method","Amount","ConfirmationState","PaymentDate"};string[] payValues={"ui-payment-110","UI-FI-110","نقدی","25.125","confirmed",values[1]};
                    for(int i=0;i<payHeaders.Length;i++){payments.Cell(1,i+1).Value=payHeaders[i];payments.Cell(2,i+1).Value=payValues[i];}workbook.SaveAs(fixture);
                }
                var financialReader=(Func<string,System.Threading.Tasks.Task>)finance.Tag;var reading=financialReader(fixture);
                WaitForImport(()=>reading.IsCompleted);if(reading.IsFaulted)throw reading.Exception;
                var stage=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="StageFinancialImportButton");
                var queued=finance.Children.OfType<ListBox>().Single(b=>b.Name=="FinancialImportQueue");
                WaitForImport(()=>finance.IsHitTestVisible&&stage.IsEnabled);
                stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));int stagedAfterFirstClick=queued.Items.Count;
                stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(stagedAfterFirstClick!=1||queued.Items.Count!=1)
                {
                    string details="AfterFirst="+stagedAfterFirstClick+"; AfterSecond="+queued.Items.Count+"; StageEnabled="+stage.IsEnabled+
                        "; FinanceEnabled="+finance.IsEnabled+"; Schema="+Convert.ToString(schema.SelectedItem)+"; Sheet="+Convert.ToString(((ComboBox)finance.Children.OfType<ComboBox>().Single(c=>c.Name=="FinancialImportSheet")).SelectedItem)+
                        "; Messages="+string.Join(" | ",finance.Children.OfType<TextBlock>().Select(text=>text.Text));
                    throw new InvalidOperationException("Import staging duplicated the same source sheet or failed to stage it. "+details);
                }
                var financeSheet=finance.Children.OfType<ComboBox>().Single(c=>c.Name=="FinancialImportSheet");
                financeSheet.SelectedIndex=1;WaitForImport(()=>finance.IsHitTestVisible&&stage.IsEnabled);stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(queued.Items.Count!=2)throw new InvalidOperationException("A second invoice sheet could not be staged independently.");
                schema.SelectedIndex=2;financeSheet.SelectedIndex=2;
                WaitForImport(()=>finance.IsHitTestVisible&&stage.IsEnabled);
                var sourceGrid=finance.Children.OfType<DataGrid>().First();var numberColumn=sourceGrid.Columns.Single(c=>Convert.ToString(c.Header)=="InvoiceNumber");
                sourceGrid.ScrollIntoView(sourceGrid.Items[0],numberColumn);Pump();
                var codeCell=numberColumn.GetCellContent(sourceGrid.Items[0]) as TextBlock;
                if(codeCell==null||codeCell.FlowDirection!=FlowDirection.LeftToRight||codeCell.Text!="UI-FI-110")throw new InvalidOperationException("RTL import preview reversed the Latin document identifier.");
                stage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(queued.Items.Count!=3)throw new InvalidOperationException("Two invoice sheets and one payment sheet did not stage together.");
                var preview=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="FinancialImportPreview");
                var commit=finance.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Name=="FinancialImportCommit");
                preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>finance.IsHitTestVisible);
                if(!commit.IsEnabled)throw new InvalidOperationException("Mapped financial UI preview rejected valid staged invoice/payment data: "+string.Join(";",finance.Children.OfType<TextBlock>().Select(t=>t.Text)));
                SaveWorkspaceImage("v110-financial-import.png");commit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>finance.IsEnabled);
                var importedRows=Database.LoadInvoices().Rows.Cast<System.Data.DataRow>().ToArray();
                var importedRow=importedRows.Single(r=>Convert.ToString(r["شماره"])=="UI-FI-110");
                var secondImportedRow=importedRows.Single(r=>Convert.ToString(r["شماره"])=="UI-FI-111");
                var imported=Database.LoadInvoiceByUid(Convert.ToString(importedRow["شناسه یکتا"]));
                var secondImported=Database.LoadInvoiceByUid(Convert.ToString(secondImportedRow["شناسه یکتا"]));
                if(imported.Paid!=25.125m||imported.DiscountAmount!=10.50m||imported.Lines.Count!=1||imported.Lines[0].GrossWeight!=100.125m||
                    secondImported.Lines.Count!=1||secondImported.Lines[0].GrossWeight!=80.25m||queued.Items.Count!=0||commit.IsEnabled)
                    throw new InvalidOperationException("Multi-sheet UI import did not preserve two independent one-line invoices, payment precision and queue reset.");
                InlineClose_Click(this,new RoutedEventArgs());Journal_Click(this,new RoutedEventArgs());
                var until=DateTime.UtcNow.AddSeconds(15);while(journalLoading!=null&&!journalLoading.IsCompleted&&DateTime.UtcNow<until){Pump();System.Threading.Thread.Sleep(10);}Pump();
                if(journalLoading==null||!journalLoading.IsCompleted)throw new InvalidOperationException("Journal did not finish loading.");
                int visibleWindowCount=Application.Current?.Windows.Cast<Window>().Count(window=>window.IsVisible)??0;
                int totalWindowCount=Application.Current?.Windows.Count??0;
                if(!InlineTitle.Text.Contains("روزنامه")||visibleWindowCount!=1)
                    throw new InvalidOperationException("Journal failed to open inline. Title="+InlineTitle.Text+"; visible-windows="+visibleWindowCount+"; total-windows="+totalWindowCount+".");
                SaveWorkspaceImage("v110-journal.png");InlineClose_Click(this,new RoutedEventArgs());
                if(MinimizeWindowButton==null || CloseWindowButton==null || FullScreenButton==null ||
                    System.Windows.Automation.AutomationProperties.GetName(MinimizeWindowButton)!="کمینه‌کردن نرم‌افزار" ||
                    System.Windows.Automation.AutomationProperties.GetName(CloseWindowButton)!="بستن نرم‌افزار" ||
                    System.Windows.Automation.AutomationProperties.GetName(FullScreenButton)!="رفتن به نمایش تمام‌صفحه")
                    throw new InvalidOperationException("Fullscreen, minimize or close controls are missing accessible names.");
                WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.CanResize;WindowState=WindowState.Normal;Pump();
                if(!FullScreenButton.IsVisible||!FullScreenButton.IsEnabled)
                    throw new InvalidOperationException("The direct fullscreen button is not visible or enabled in normal window mode.");
                FullScreenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
                if(WindowStyle!=WindowStyle.None||WindowState!=WindowState.Maximized)
                    throw new InvalidOperationException("Activating the direct fullscreen button did not restore borderless fullscreen mode.");
                Database.SetSetting("AnimationLevel","2");SettingsNavButton.Focus();Pump();
                if(SettingsNavButton.HasAnimatedProperties||NavigationRail.ActualWidth!=72)
                    throw new InvalidOperationException("Navigation rail expanded or animated under the advanced visual profile.");
            }
            finally{Database.SetSetting("AnimationLevel",previous);}
        }

        private void RunWeighbridgeLedgerSmoke(TabControl tabs,Func<string,long> countRows,long invoicesBefore,long invoiceLinesBefore,
            long paymentsBefore,long accountsBefore,long financeKeysBefore,long invoiceHistoryBefore)
        {
            tabs.SelectedIndex=1;Pump();
            var root=((TabItem)tabs.Items[1]).Content as DockPanel;
            var grid=root?.FindName("WeighbridgeLedgerGrid") as DataGrid;
            var add=root?.FindName("WeighbridgeLedgerAddButton") as Button;
            var costButton=root?.FindName("WeighbridgeLedgerTransportCostButton") as Button;
            var refresh=root?.FindName("WeighbridgeLedgerRefreshButton") as Button;
            var popup=root?.FindName("WeighbridgeTransportCostPopup") as System.Windows.Controls.Primitives.Popup;
            var costInput=root?.FindName("WeighbridgeTransportCostTextBox") as TextBox;
            var costSave=root?.FindName("WeighbridgeTransportCostSaveButton") as Button;
            if(root==null||grid==null||add==null||costButton==null||refresh==null||popup==null||costInput==null||costSave==null||grid.Items.Count<1)
                throw new InvalidOperationException("Operational weighbridge ledger controls or its first ready row are missing.");
            string[] requiredHeaders={"تاریخ","ساعت","نوع عملیات","طرف حساب","تعداد سبد","وزن باسکول (kg)","مبلغ (ریال)"};
            if(grid.Columns.Count<requiredHeaders.Length||!requiredHeaders.SequenceEqual(grid.Columns.Take(requiredHeaders.Length).Select(column=>Convert.ToString(column.Header))))
                throw new InvalidOperationException("Weighbridge ledger columns must start with date, time, operation, counterparty, basket count, scale weight and amount in that order.");
            if(Convert.ToString(grid.Columns[grid.Columns.Count-1].Header)!="ثبت"||Convert.ToString(grid.Columns[grid.Columns.Count-2].Header)!="+ ستون")
                throw new InvalidOperationException("The small add-column action must sit immediately before, and remain separate from, the green row-registration check.");
            var amountColumn=grid.Columns[6] as DataGridTextColumn;
            var productColumn=grid.Columns.OfType<DataGridComboBoxColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="محصول");
            var addColumn=grid.Columns.OfType<DataGridTemplateColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="+ ستون");
            var descriptionColumn=grid.Columns.OfType<DataGridTextColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="توضیحات");
            string[] cargoHeaders={"گروه","زیرگروه","محصول","تعداد سبد","وزن باسکول (kg)","نوع سبد حمل","تارهٔ دستی هر سبد (kg)","پلاک ایرانی","نام راننده","موبایل راننده","هزینهٔ حمل","وزن تجمعی خروجی"};
            var cargoColumns=grid.Columns.Where(column=>cargoHeaders.Contains(Convert.ToString(column.Header))).ToArray();
            Action<bool> assertCargoColumnsVisible=visible=>
            {
                Visibility expectedVisibility=visible?Visibility.Visible:Visibility.Collapsed;
                if(cargoColumns.Length!=cargoHeaders.Length||cargoColumns.Any(column=>column.Visibility!=expectedVisibility))
                    throw new InvalidOperationException("All cargo-specific fields must be shown only for purchase/sale operations.");
            };
            var amountBinding=amountColumn?.Binding as System.Windows.Data.Binding;
            var operationColumn=grid.Columns.OfType<DataGridComboBoxColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="نوع عملیات");
            var basketTypeColumn=grid.Columns.OfType<DataGridComboBoxColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="نوع سبد حمل");
            var manualTareColumn=grid.Columns.OfType<DataGridTextColumn>().SingleOrDefault(column=>Convert.ToString(column.Header)=="تارهٔ دستی هر سبد (kg)");
            var manualTareBinding=manualTareColumn?.Binding as System.Windows.Data.Binding;
            if(amountBinding?.Path?.Path!="Amount"||operationColumn?.ItemsSource==null||productColumn==null||addColumn?.CellTemplate==null||
                !operationColumn.ItemsSource.Cast<string>().Contains("درآمد")||!operationColumn.ItemsSource.Cast<string>().Contains("انعام")||
                basketTypeColumn?.ItemsSource==null||manualTareBinding?.Path?.Path!="ManualTareKg")
                throw new InvalidOperationException("Amount, basket-type/manual-tare bindings, or income/tip operation choices are missing from the weighbridge ledger.");
            var initial=grid.Items[0] as WeighbridgeLedgerUiRow;
            if(initial==null||!initial.IsDraft||string.IsNullOrWhiteSpace(initial.EventDateFA)||string.IsNullOrWhiteSpace(initial.EventTime)||
                initial.CanAddCustomFields||descriptionColumn==null||descriptionColumn.Visibility!=Visibility.Collapsed)
                throw new InvalidOperationException("A new weighbridge row must begin with only date, time, operation and counterparty editable until an operation is selected.");
            int draftCount=grid.Items.OfType<WeighbridgeLedgerUiRow>().Count(row=>row.IsDraft);
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
            if(grid.Items.OfType<WeighbridgeLedgerUiRow>().Count(row=>row.IsDraft)!=draftCount+1||
                !(grid.Items[0] is WeighbridgeLedgerUiRow addedDraft)||!addedDraft.IsDraft)
                throw new InvalidOperationException("The plus control did not prepend a new ready-to-enter weighbridge row.");
            addedDraft.OperationDisplay="درآمد";addedDraft.Amount="۲۵۰۰۰";Pump();
            assertCargoColumnsVisible(false);
            if(!addedDraft.CanEnterAmount||!addedDraft.CanAddCustomFields||addedDraft.Amount!="۲۵۰۰۰"||amountColumn.Visibility!=Visibility.Visible||productColumn.Visibility!=Visibility.Collapsed||descriptionColumn.Visibility!=Visibility.Visible)
                throw new InvalidOperationException("Selecting income must immediately reveal the required amount/description fields and enable row-specific extra columns.");
            addedDraft.OperationDisplay="فروش";Pump();
            assertCargoColumnsVisible(true);
            if(addedDraft.CanEnterAmount||addedDraft.Amount.Length!=0||amountColumn.Visibility!=Visibility.Collapsed||productColumn.Visibility!=Visibility.Visible)
                throw new InvalidOperationException("Changing to a cargo operation must clear the amount and immediately reveal required cargo fields.");
            addedDraft.OperationDisplay="انعام";Pump();
            assertCargoColumnsVisible(false);
            if(!addedDraft.CanEnterAmount||amountColumn.Visibility!=Visibility.Visible||productColumn.Visibility!=Visibility.Collapsed)
                throw new InvalidOperationException("Tip operation must immediately reveal the amount and hide cargo-only fields.");
            addedDraft.Amount="۵۰۰۰";addedDraft.OperationDisplay="فروش";
            if(addedDraft.CanEnterAmount||addedDraft.Amount.Length!=0)
                throw new InvalidOperationException("Changing from tip to sale must discard the disallowed amount.");

            Customer account=customers.FirstOrDefault();CatalogProduct product=Catalog.Products().FirstOrDefault();
            if(account==null||product==null)throw new InvalidOperationException("Synthetic ledger smoke needs an existing test account and catalog product.");
            string date=Core.JalaliDate.Format(DateTime.Today),time="23:57:17";
            string basketType=string.IsNullOrWhiteSpace(product.BasketName)?"سبد آزمون دفتر":product.BasketName;
            const string manualExtraTitle="شناسه محموله آزمایشی";
            addedDraft.EventDateFA=date;addedDraft.EventTime=time;addedDraft.OperationDisplay="فروش";
            addedDraft.AccountCode=account.Code;addedDraft.AccountDisplay=account.Name;addedDraft.ProductGroupDisplay=product.CargoName;
            addedDraft.ProductSubgroupDisplay="زیرگروه آزمایشی";addedDraft.ProductDisplay=product.Name;addedDraft.BasketTypeDisplay=basketType;
            addedDraft.BasketCount="3";addedDraft.ManualTareKg="0.5";
            const string testPlate="12 ب 345 67";
            VehicleDriverService.Save(testPlate,"رانندهٔ قبلی آزمایش","09121234567");
            addedDraft.GrossWeight="100.125";addedDraft.VehiclePlate="۱۲ ب ۳۴۵ ۶۷";Pump();
            if(addedDraft.DriverName!="رانندهٔ قبلی آزمایش"||addedDraft.DriverPhone!="09121234567")
                throw new InvalidOperationException("Entering a weighbridge plate did not autofill its latest saved driver combination.");
            addedDraft.DriverName="رانندهٔ ردیف آزمایش";addedDraft.DriverPhone="09129876543";
            addedDraft.Description="ردیف آزمایشی دفتر";
            addedDraft.SetExtraField("CUSTOM_SMOKE",manualExtraTitle,"بارنامه-آزمون-۱۵");
            EnsureWeighbridgeExtraFieldColumn(grid,addColumn,manualExtraTitle,"CUSTOM_SMOKE",grid.CellStyle);
            if(grid.Columns.OfType<DataGridTextColumn>().All(column=>(column.Binding as System.Windows.Data.Binding)?.Path?.Path!="ExtraFieldValues[CUSTOM_SMOKE]")||
                grid.Columns.IndexOf(addColumn)!=grid.Columns.Count-2)
                throw new InvalidOperationException("A custom manual-entry field must appear before the separate add-column and row-confirm actions.");
            grid.SelectedItem=addedDraft;Pump();
            costButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
            if(!popup.IsOpen)throw new InvalidOperationException("Transport-cost control did not open its popup.");
            costInput.Text="۱۲۵۰۰۰";costSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
            if(popup.IsOpen||addedDraft.TransportCost!="125000")throw new InvalidOperationException("Transport-cost popup did not normalize and apply the synthetic amount.");

            long rowsBefore=countRows("WeighbridgeRows"),eventsBefore=countRows("OperationEvents");
            int backupsBefore=Directory.Exists(DatabaseBackupService.BackupDirectory)
                ?Directory.GetFiles(DatabaseBackupService.BackupDirectory,"InvoiceStudio-*.db").Length:0;
            DataGridTemplateColumn confirm=grid.Columns.OfType<DataGridTemplateColumn>().Single(column=>Convert.ToString(column.Header)=="ثبت");
            Action<WeighbridgeLedgerUiRow> clickConfirm=row=>
            {
                grid.SelectedItem=row;grid.ScrollIntoView(row,confirm);Pump();grid.UpdateLayout();
                var button=FindChild<Button>(confirm.GetCellContent(row));
                if(button==null||!button.IsEnabled||Convert.ToString(button.Content)!="✓"||button.MinWidth>30||!Equals(button.Foreground,Brushes.ForestGreen))
                    throw new InvalidOperationException("A ready ledger row is missing its small green confirmation check.");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForImport(()=>root.IsEnabled);Pump();
            };
            clickConfirm(addedDraft);
            if(countRows("WeighbridgeRows")!=rowsBefore+1||countRows("OperationEvents")!=eventsBefore+1)
                throw new InvalidOperationException("Manual ledger entry and its audit event were not committed atomically.");
            if(!Convert.ToString(((TextBlock)root.FindName("WeighbridgeLedgerMessage")).Text).Contains("پشتیبان پیش از ثبت"))
                throw new InvalidOperationException("Manual ledger entry did not report its mandatory pre-write backup.");
            int backupsAfter=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"InvoiceStudio-*.db").Length;
            if(backupsAfter!=backupsBefore+1)throw new InvalidOperationException("Manual ledger commit did not create exactly one required database backup.");

            var ledgerRecords=WeighbridgeLedgerService.LoadRows();
            WeighbridgeLedgerRecord stored=ledgerRecords.Single(row=>row.EventDateFA==date&&row.EventTime==time);
            if(ledgerRecords.Where(row=>row.OperationDisplay=="خرید").Any(row=>!string.IsNullOrEmpty(row.CumulativeOutboundWeight)))
                throw new InvalidOperationException("Inbound purchase rows must not be counted in the cumulative outbound total.");
            bool hasStoredExtra=stored.ExtraFields.TryGetValue(manualExtraTitle,out string storedExtra);
            if(stored.OperationDisplay!="فروش"||stored.AccountCode!=account.Code||stored.ProductDisplay!=product.Name||
                stored.ProductGroupDisplay!=product.CargoName||stored.ProductSubgroupDisplay!="زیرگروه آزمایشی"||
                stored.BasketTypeDisplay!=basketType||stored.BasketCount!="3"||stored.ManualTareKg!="0.5"||
                stored.GrossWeight!="100.125"||stored.Amount.Length!=0||stored.VehiclePlate!=testPlate||
                stored.DriverName!="رانندهٔ ردیف آزمایش"||stored.DriverPhone!="09129876543"||
                stored.TransportCost!="125000"||stored.CumulativeOutboundWeight!="100.125"||!hasStoredExtra||storedExtra!="بارنامه-آزمون-۱۵")
                throw new InvalidOperationException("The synthetic operational ledger did not preserve its reference fields, optional vehicle/driver, transport cost or outbound cumulative weight.");
            VehicleDriverRecord latestDriver=VehicleDriverService.Find(testPlate);
            if(latestDriver==null||latestDriver.DriverName!="رانندهٔ ردیف آزمایش"||latestDriver.DriverPhone!="09129876543")
                throw new InvalidOperationException("Registering a ledger row did not immediately remember the new plate/driver combination.");
            using(var connection=Database.Open())using(var command=connection.CreateCommand())
            {
                command.CommandText="SELECT PayloadJson,PayloadHash,WorkflowStatus FROM WeighbridgeRows WHERE EventDateFA=@date AND EventTime=@time";
                command.Parameters.AddWithValue("@date",date);command.Parameters.AddWithValue("@time",time);
                using(var reader=command.ExecuteReader())
                {
                    if(!reader.Read()||reader.GetString(2)!="محاسبه نشده")throw new InvalidOperationException("Manual ledger row did not retain the initial weighbridge workflow state.");
                    var payload=WeighbridgeImportService.ReadStoredPayload(reader.GetString(0),reader.GetString(1));
                    if(payload["WEIGH.VEHICLE_PLATE"]!=testPlate||payload["WEIGH.DRIVER_NAME"]!="رانندهٔ ردیف آزمایش"||
                        payload["WEIGH.DRIVER_PHONE"]!="09129876543"||payload["WEIGH.TRANSPORT_COST_IRR"]!="125000"||
                        payload["WEIGH.BASKET_TYPE_DISPLAY"]!=basketType||payload["WEIGH.MANUAL_TARE_KG"]!="0.5"||
                        payload["WEIGH.AMOUNT_IRR"]!=""||payload["WEIGH.CUMULATIVE_WEIGHT_KG"]!="100.125"||
                        payload["EXTRA:"+manualExtraTitle]!="بارنامه-آزمون-۱۵")
                        throw new InvalidOperationException("Manual ledger payload hash or exact plate/cost/cumulative values failed round-trip verification.");
                }
                command.CommandText="SELECT COUNT(*) FROM OperationEvents WHERE EventType='WEIGH_MANUAL_CREATE' AND Module='Weighbridge'";
                if(Convert.ToInt32(command.ExecuteScalar())!=1)throw new InvalidOperationException("Manual ledger event type or module was not recorded.");
            }
            if(countRows("Invoices")!=invoicesBefore||countRows("InvoiceLines")!=invoiceLinesBefore||countRows("Payments")!=paymentsBefore||
                countRows("Customers")!=accountsBefore||countRows("FinancialImportKeys")!=financeKeysBefore||countRows("InvoiceHistory")!=invoiceHistoryBefore)
                throw new InvalidOperationException("Operational weighbridge entry changed financial, account or invoice history tables.");

            var duplicate=grid.Items.OfType<WeighbridgeLedgerUiRow>().FirstOrDefault(row=>row.IsDraft);
            if(duplicate==null)throw new InvalidOperationException("A fresh blank entry row was not restored after ledger commit.");
            duplicate.EventDateFA=date;duplicate.EventTime=time;duplicate.OperationDisplay="فروش";duplicate.AccountCode=account.Code;
            duplicate.ProductDisplay=product.Name;duplicate.ProductGroupDisplay=product.CargoName;duplicate.BasketTypeDisplay=basketType;
            duplicate.BasketCount="3";duplicate.ManualTareKg="0.5";duplicate.GrossWeight="100.125";duplicate.VehiclePlate="12 ب 345 67";
            int backupsBeforeDuplicate=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"InvoiceStudio-*.db").Length;
            clickConfirm(duplicate);
            if(countRows("WeighbridgeRows")!=rowsBefore+1||countRows("OperationEvents")!=eventsBefore+1||
                Directory.GetFiles(DatabaseBackupService.BackupDirectory,"InvoiceStudio-*.db").Length!=backupsBeforeDuplicate)
                throw new InvalidOperationException("A manual duplicate was not blocked before backup or persistence.");
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
            if(!duplicate.IsDirty||duplicate.VehiclePlate!="12 ب 345 67")
                throw new InvalidOperationException("Reloading ledger reference data discarded an unsaved draft.");
            duplicate.EventDateFA="";duplicate.EventTime="";duplicate.OperationDisplay="";duplicate.AccountCode="";duplicate.ProductDisplay="";
            duplicate.ProductGroupDisplay="";duplicate.ProductSubgroupDisplay="";duplicate.BasketTypeDisplay="";
            duplicate.BasketCount="";duplicate.ManualTareKg="";duplicate.GrossWeight="";
            duplicate.VehiclePlate="";duplicate.DriverName="";duplicate.DriverPhone="";duplicate.TransportCost="";duplicate.Description="";duplicate.MarkClean();
            if(root.Tag is Action refreshLedger)refreshLedger();
            var fresh=grid.Items[0] as WeighbridgeLedgerUiRow;
            if(fresh==null||!fresh.IsDraft||fresh.VehiclePlate.Length>0||fresh.DriverName.Length>0||fresh.DriverPhone.Length>0||
                fresh.ProductDisplay.Length>0||grid.Items.OfType<WeighbridgeLedgerUiRow>().Count(row=>row.IsDraft)!=1)
                throw new InvalidOperationException("Refreshing the synthetic ledger fixture did not leave one clean ready row at the top.");

            var optionalVehicleEntry=new WeighbridgeLedgerEntry
            {
                EventDateFA=Core.JalaliDate.Format(DateTime.Today.AddDays(400)),EventTime="00:00:01",OperationDisplay="فروش",
                AccountCode=account.Code,AccountDisplay=account.Name,ProductGroupDisplay=product.CargoName,
                ProductDisplay=product.Name,BasketTypeDisplay=basketType,BasketCount="1",GrossWeight="12.5",
                VehiclePlate="",DriverName="",DriverPhone=""
            };
            WeighbridgeLedgerService.SaveManual(optionalVehicleEntry,out string optionalVehicleRecordId);
            WeighbridgeLedgerRecord optionalVehicleRecord=WeighbridgeLedgerService.LoadRows().Single(row=>row.RecordId==optionalVehicleRecordId);
            if(optionalVehicleRecord.EventDateFA!=optionalVehicleEntry.EventDateFA||optionalVehicleRecord.AccountCode!=account.Code||
                optionalVehicleRecord.GrossWeight!="12.5"||optionalVehicleRecord.VehiclePlate!=""||
                optionalVehicleRecord.DriverName!=""||optionalVehicleRecord.DriverPhone!="")
                throw new InvalidOperationException("An outbound row with its date, party and scale weight could not be saved without optional plate/driver data.");
        }
    }
}
