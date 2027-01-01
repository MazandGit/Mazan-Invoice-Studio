using System;
using System.IO;
using System.Globalization;
using System.Data.SQLite;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    public partial class App : Application
    {
        private static bool selfTestProgressEnabled;

        protected override void OnStartup(StartupEventArgs e)
        {
            NumericSpinner.Install();
            bool upgradeFromV08=e.Args.Any(x=>string.Equals(x,"--upgrade-check-v08",StringComparison.OrdinalIgnoreCase));
            bool upgradeCheck=upgradeFromV08 || e.Args.Any(x=>string.Equals(x,"--upgrade-check",StringComparison.OrdinalIgnoreCase));
            bool selfTest = upgradeCheck || e.Args.Any(x => string.Equals(x, "--self-test", StringComparison.OrdinalIgnoreCase));
            selfTestProgressEnabled=selfTest;
            if (selfTest) EnsureIsolatedSelfTestDataDirectory();
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            RuntimeDiagnostics.Install(this,selfTest);
            base.OnStartup(e);
            try
            {
                if(selfTest)Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG","1");
                Database.Initialize();
                if (selfTest)
                {
                    ShutdownMode=ShutdownMode.OnExplicitShutdown;
                    UserSecurityService.ActivateSession(new AuthenticatedUserSession
                    {
                        UserId = "ci-self-test", Username = "ci-self-test", DisplayName = "CI Smoke Test", Role = "administrator", IsTestSession = true
                    });
                    if(upgradeCheck)UpgradeCheck.Run(upgradeFromV08);
                    else
                    {
                        RunSmokeTest();
                        SalesBalanceReportSmoke.Run();
                    }
                    File.WriteAllText(Path.Combine(Database.DataDirectory, "self-test.log"),
                        "PASS " + DateTime.UtcNow.ToString("s") + Environment.NewLine);
                    Shutdown(0);
                }
                else
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var loginWindow = new UserLoginWindow();
                    if (loginWindow.ShowDialog() != true)
                    {
                        UserSecurityService.ClearSession();
                        Shutdown(0);
                        return;
                    }
                    var mainWindow = new MainWindow();
                    ShutdownMode=ShutdownMode.OnMainWindowClose;
                    MainWindow = mainWindow;
                    mainWindow.Show();
                }
            }
            catch (Exception ex)
            {
                if (selfTest)
                {
                    SetSmokeProgress("self-test exception: "+ex.GetType().Name+": "+ex.Message);
                    Directory.CreateDirectory(Database.DataDirectory);
                    string failurePath=Path.Combine(Database.DataDirectory,"self-test-failure.txt");
                    if(File.Exists(failurePath))File.AppendAllText(failurePath,Environment.NewLine+"--- Smoke runner failure ---"+Environment.NewLine+ex);
                    else File.WriteAllText(failurePath,ex.ToString());
                    Shutdown(1);
                }
                else
                {
                    string diagnosticPath = RuntimeDiagnostics.Record("startup-error", ex);
                    string report = string.IsNullOrWhiteSpace(diagnosticPath) ? "گزارش فنی ساخته نشد." : "گزارش فنی کامل: " + diagnosticPath;
                    MessageBox.Show("راه‌اندازی برنامه یا پایگاه داده ناموفق بود:\n" + ex.Message +
                        "\n\nپایگاه داده را حذف نکنید؛ این کار ممکن است سوابق را از بین ببرد. فایل فعال: " + Database.DbPath +
                        "\nپشتیبان‌ها: " + DatabaseBackupService.BackupDirectory + "\n" + report,
                        "خطای راه‌اندازی", MessageBoxButton.OK, MessageBoxImage.Error);
                    Shutdown(1);
                }
            }
        }

        private static void EnsureIsolatedSelfTestDataDirectory()
        {
            string configured = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string normalDataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Mazandasht", "InvoiceStudio");
            bool pointsAtNormalData = false;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                try
                {
                    pointsAtNormalData = string.Equals(Path.GetFullPath(configured).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        Path.GetFullPath(normalDataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase);
                }
                catch { pointsAtNormalData = true; }
            }

            if (string.IsNullOrWhiteSpace(configured) || pointsAtNormalData)
            {
                string isolated = Path.Combine(Path.GetTempPath(), "MindMazan-SelfTest-" + Guid.NewGuid().ToString("N"));
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", isolated);
            }
        }

        private static void AssertSelfTestDataIsolation()
        {
            string isolated = Path.GetFullPath(Database.DataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normal = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Mazandasht", "InvoiceStudio")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(isolated, normal, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Self-test refused to run against the normal user database; choose an isolated MAZAN_INVOICE_DATA_DIR.");
        }

        private static bool IsInsideDirectory(string path, string directory)
        {
            string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(path);
            return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        internal static void SetSmokeProgress(string phase)
        {
            if(!selfTestProgressEnabled)return;
            try{File.WriteAllText(Path.Combine(Database.DataDirectory,"self-test-progress.txt"),DateTime.UtcNow.ToString("o")+" "+phase+Environment.NewLine);}catch{}
        }

        private static void RunSmokeTest()
        {
            NumericSpinner.RunSmoke();
            AssertSelfTestDataIsolation();
            SetSmokeProgress("self-test started; isolated database/archive path verified");
            decimal parsed;
            if (!LocalizedNumberParser.TryParseDecimal("۱٬۲۳۴٫۵۶", out parsed) || parsed != 1234.56m)
                throw new InvalidOperationException("Localized number parser smoke test failed.");

            var invoice = new Invoice
            {
                InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                CustomerName = "CI Smoke Test",
                CustomerCode = "CI-001",
                Status = "پیش‌نویس",
                Options = new InvoiceOptions { Kind = "purchase" },
                DiscountAmount = 1000m,
                ExtraCost = 500m,
                RoundingUnit = 1m,
                RoundingDirection = "nearest"
            };
            invoice.Lines.Add(new InvoiceLine
            {
                ProductName = "Smoke Product",
                BasketName = "Smoke Basket",
                BasketCount = 10,
                GrossWeight = 100m,
                TarePerBasket = 0.5m,
                LossPercent = 2m,
                Price = 1000m
            });
            invoice.Lines[0].SetRounding(invoice.RoundingUnit, invoice.RoundingDirection);
            invoice.Payments.Add(new Payment
            {
                Method = "نقدی",
                Amount = 10000m,
                PaymentDate = DateTime.Now
            });

            if (invoice.Lines[0].NetWeight != 93.1m ||
                invoice.Lines[0].BillableNetWeight != 93m ||
                invoice.Lines[0].Amount != 93000m ||
                invoice.Total != 92500m ||
                invoice.Balance != 82500m)
                throw new InvalidOperationException("Invoice calculation smoke test failed.");

            Database.SaveInvoice(invoice);
            var loaded = Database.LoadInvoiceByUid(invoice.Uid);
            if (loaded == null || loaded.Lines.Count != 1 || loaded.Payments.Count != 1 ||
                loaded.Lines[0].BillableNetWeight != 93m || loaded.Balance != 82500m)
                throw new InvalidOperationException("SQLite save/load smoke test failed.");

            var exactInvoice = new Invoice
            {
                InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                CustomerName = "Decimal Precision Smoke Test",
                CustomerCode = "CI-DECIMAL",
                Status = "پیش‌نویس"
            };
            exactInvoice.Lines.Add(new InvoiceLine
            {
                ProductName = "Decimal Product",
                BasketName = "Decimal Basket",
                BasketCount = 1,
                GrossWeight = 0.3m,
                TarePerBasket = 0.1m,
                LossPercent = 0m,
                Price = 0.1m
            });
            Database.SaveInvoice(exactInvoice);
            var exactLoaded = Database.LoadInvoiceByUid(exactInvoice.Uid);
            if (exactLoaded == null || exactLoaded.Lines[0].GrossWeight != 0.3m ||
                exactLoaded.Lines[0].TarePerBasket != 0.1m || exactLoaded.Lines[0].NetWeight != 0.2m ||
                exactLoaded.Lines[0].Price != 0.1m || exactLoaded.Lines[0].Amount != 0.02m)
                throw new InvalidOperationException("Exact decimal SQLite persistence smoke test failed.");

            string smokeDataDirectory = Database.DataDirectory;
            string backup = DatabaseBackupService.CreateBackup(
                Path.Combine(smokeDataDirectory, "ci-smoke-backup.db"));
            if (!IsInsideDirectory(backup, smokeDataDirectory))
                throw new InvalidOperationException("The backup/restore smoke test escaped its isolated data directory.");

            // Mutate the live database after taking the snapshot. Restore must replace the full database,
            // not merge the backup into the changed state.
            exactInvoice.Lines[0].Price = 0.2m;
            Database.SaveInvoice(exactInvoice);
            var postBackupInvoice = new Invoice
            {
                InvoiceNumber = Database.ReserveNextInvoiceNumber(DateTime.Today),
                CustomerName = "Post-backup Restore Smoke Test",
                CustomerCode = "CI-POST-BACKUP",
                Status = "پیش‌نویس"
            };
            postBackupInvoice.Lines.Add(new InvoiceLine { ProductName = "Post-backup Product", GrossWeight = 1m, Price = 1m });
            Database.SaveInvoice(postBackupInvoice);
            string restoreBackupDirectory = DatabaseBackupService.BackupDirectory;
            var existingRestoreSafetyCopies = new System.Collections.Generic.HashSet<string>(
                Directory.Exists(restoreBackupDirectory)
                    ? Directory.GetFiles(restoreBackupDirectory, "BeforeRestore-*.db")
                    : Array.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);

            DatabaseBackupService.RestoreBackup(backup, true);
            loaded = Database.LoadInvoiceByUid(invoice.Uid);
            exactLoaded = Database.LoadInvoiceByUid(exactInvoice.Uid);
            if (loaded == null || exactLoaded == null || exactLoaded.Lines[0].Price != 0.1m ||
                exactLoaded.Lines[0].Amount != 0.02m || Database.LoadInvoiceByUid(postBackupInvoice.Uid) != null)
                throw new InvalidOperationException("SQLite backup/restore did not replace post-backup edits and rows with the isolated snapshot.");
            string[] newRestoreSafetyCopies = Directory.GetFiles(restoreBackupDirectory, "BeforeRestore-*.db")
                .Where(path => !existingRestoreSafetyCopies.Contains(path)).ToArray();
            if (newRestoreSafetyCopies.Length != 1 || newRestoreSafetyCopies.Any(path => !IsInsideDirectory(path, smokeDataDirectory)))
                throw new InvalidOperationException("Restore did not create exactly one safety copy inside the isolated test directory.");
            using (var safetyCopy = new SQLiteConnection("Data Source=" + newRestoreSafetyCopies[0] + ";Version=3;Read Only=True;Pooling=False;"))
            {
                safetyCopy.Open();
                using (var command = safetyCopy.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(*) FROM Invoices WHERE Uid=@uid";
                    command.Parameters.AddWithValue("@uid", postBackupInvoice.Uid);
                    if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("Restore safety copy did not preserve the post-backup database state.");
                }
            }

            string isolatedExcelPath = ExcelArchive.EffectivePath;
            if (!IsInsideDirectory(isolatedExcelPath, smokeDataDirectory))
                throw new InvalidOperationException("The Excel archive smoke test escaped its isolated data directory.");
            ExcelArchive.Upsert(loaded);
            if (!File.Exists(isolatedExcelPath))
                throw new InvalidOperationException("Excel archive creation smoke test failed.");

            int count = ExcelArchive.RebuildAll();
            if (count != 2 || !File.Exists(isolatedExcelPath))
                throw new InvalidOperationException("Excel archive rebuild smoke test failed.");

            SetSmokeProgress("database/archive smoke complete; print document smoke starting");
            var document = InvoiceDocument.Build(loaded);
            var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.ComputePageCount();
            if (paginator.PageCount < 1)
                throw new InvalidOperationException("Invoice print document pagination smoke test failed.");

            foreach(var paper in new[]{"A4","A5"})
            {
                Database.SetSetting("PrintPaper",paper);
                var single=InvoiceDocument.Printable(loaded);
                var viewer=new System.Windows.Controls.FlowDocumentPageViewer {Document=single};
                viewer.Measure(new Size(1000,900));viewer.Arrange(new Rect(0,0,1000,900));viewer.UpdateLayout();
                var text=new TextRange(single.ContentStart,single.ContentEnd).Text;
                if(text.Any(ch=>ch>='0' && ch<='9') || !text.Contains("تحویل کالا به‌تنهایی تأیید دریافت وجه یا تسویه نیست"))throw new InvalidOperationException("Persian print / receipt separation failed.");
                var pp=((IDocumentPaginatorSource)single).DocumentPaginator;pp.ComputePageCount();
                var visual=pp.GetPage(0).Visual;
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)single.PageWidth,(int)single.PageHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);bitmap.Render(visual);
                using(var output=File.Create(Path.Combine(Database.DataDirectory,"invoice-"+paper+".png"))) {var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));png.Save(output);}
            }
            Database.SetSetting("PrintPaper","A4");
            Database.SetSetting("PrintFitOnePage","False");
            InvoiceDocument.Printable(loaded);
            foreach(string invoiceKind in new[]{"purchase","sale"})
            {
                var oversized=new Invoice { InvoiceNumber="PAGE-"+invoiceKind, CustomerName="Overflow fixture" };
                oversized.Options.Kind=invoiceKind;
                oversized.Options.KindUnconfirmed=false;
                for(int i=0;i<100;i++)oversized.Lines.Add(new InvoiceLine {ProductName="Overflow"+i,GrossWeight=1,Price=1});
                var oversizedDocument=InvoiceDocument.Printable(oversized);
                var oversizedPages=((IDocumentPaginatorSource)oversizedDocument).DocumentPaginator;oversizedPages.ComputePageCount();
                string oversizedText=new TextRange(oversizedDocument.ContentStart,oversizedDocument.ContentEnd).Text;
                if(oversizedPages.PageCount<2)
                    throw new InvalidOperationException("Automatic multi-page printing did not paginate the large "+invoiceKind+" invoice.");
                for(int row=0;row<100;row++)
                    if(!oversizedText.Contains("Overflow"+PersianText.Digits(row.ToString(CultureInfo.InvariantCulture))))
                        throw new InvalidOperationException("Multi-page "+invoiceKind+" invoice omitted row "+row.ToString(CultureInfo.InvariantCulture)+".");
            }
            SetSmokeProgress("print pagination smoke complete; policy migration rollback starting");
            RunPolicyMigrationRollback();
            SetSmokeProgress("legacy migration smoke starting");
            RunLegacyMigrationSmokeTest();
            foreach(var smoke in new Action[]
            {
                RoleMigrationSmoke.Run,UserSecuritySmoke.Run,EmployeeDirectorySmoke.Run,BusinessOperationsUpgradeSmoke.Run,OperationalRegisterUpgradeSmoke.Run,EmployeeWorkLedgerSmoke.Run,ContactBookSmoke.Run,VehicleDriverHistoryUpgradeSmoke.Run,TransferSmoke.Run,SettlementSmoke.Run,AccountSmoke.Run,LossSmoke.Run,
                FinancialImportSmoke.Run,InvoiceDeletionSmoke.Run,IssuedInvoiceReversalSmoke.Run,WeighbridgeMigrationSmoke.Run,WeighbridgeInvoiceLinkUpgradeSmoke.Run,WeighbridgeInvoiceLinkSmoke.Run,
                BankTransactionAllocationSmoke.Run,AttachmentEvidenceSmoke.Run,BankTransactionImportSmoke.Run,BasketLedgerSmoke.Run,
                MiscellaneousPurchaseSmoke.Run,ChequeRegisterSmoke.Run,BankCatalogSmoke.Run,ReminderServiceSmoke.Run,
                SalesProductReportUpgradeSmoke.Run,SalesProductReportSmoke.Run
            })
            {
                SetSmokeProgress("service smoke: "+smoke.Method.DeclaringType.Name);
                smoke();
            }
            SetSmokeProgress("full-screen login and DPAPI remembered-credentials smoke");
            RunLoginWindowSmoke();
            SetSmokeProgress("private HTTPS remote-dashboard smoke with isolated synthetic accounts and invoices");
            RemoteDashboardSmoke.Run();
            SetSmokeProgress("creating main window");
            var ui=new MainWindow();ui.Show();ui.Activate();
            var uiSmokes=new System.Collections.Generic.KeyValuePair<string,Action>[]
            {
                new System.Collections.Generic.KeyValuePair<string,Action>("dashboard",ui.RunDashboardSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("professional UI",ui.RunProfessionalSmokeTest),
                new System.Collections.Generic.KeyValuePair<string,Action>("v0.5",ui.RunV050Smoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("workspace",ui.RunWorkspaceSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("v0.8",ui.RunV080Smoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("v0.8.1",ui.RunV081Smoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("v0.11",ui.RunV011Smoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("v1.1 imports",ui.RunV110Smoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("weighbridge invoice link",ui.RunWeighbridgeInvoiceSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("independent basket ledger",()=>BasketLedgerUiSmoke.Run(ui)),
                new System.Collections.Generic.KeyValuePair<string,Action>("miscellaneous purchase window",ui.RunMiscPurchaseWindowSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("visual profiles",ui.RunVisualProfilesSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("MindMazan about",ui.RunMindMazanAboutSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("gallery",ui.RunGallery),
                new System.Collections.Generic.KeyValuePair<string,Action>("sales product grade packaging report",ui.RunSalesProductReportSmoke),
                new System.Collections.Generic.KeyValuePair<string,Action>("save and exit",ui.RunWindowActionsSmoke)
            };
            foreach(var smoke in uiSmokes){SetSmokeProgress("UI smoke: "+smoke.Key);smoke.Value();}
            SetSmokeProgress("closing main window");ui.Close();SetSmokeProgress("self-test complete");
        }

        private static void RunLoginWindowSmoke()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            Window originalMainWindow = Application.Current?.MainWindow;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-Login-Window-Smoke-" + Guid.NewGuid().ToString("N"));
            UserLoginWindow login = null;
            UserLoginWindow firstRunLogin = null;
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                UserSecurityService.Initialize();
                const string smokePassword = "LoginSmoke123!";
                if (UserSecurityService.UserCount() != 0)
                    throw new InvalidOperationException("The first-run login smoke fixture unexpectedly contains a local user.");
                AuthenticatedUserSession sessionBeforeFirstRunWindow = UserSecurityService.CurrentSession;
                firstRunLogin = new UserLoginWindow();
                CheckBox firstRunRemember = FindLoginElement<CheckBox>(firstRunLogin, "RememberLoginCredentialsCheck");
                TextBox firstRunUsername = FindLoginElement<TextBox>(firstRunLogin, "LocalLoginUsername");
                if (firstRunRemember == null || firstRunRemember.IsChecked != false ||
                    firstRunUsername == null || !firstRunUsername.IsReadOnly ||
                    !ReferenceEquals(sessionBeforeFirstRunWindow, UserSecurityService.CurrentSession))
                    throw new InvalidOperationException("First-administrator setup did not default to opt-out without changing the current session.");
                LoginPreference.ApplyRememberedCredentials(firstRunRemember.IsChecked == true,
                    UserSecurityService.DeveloperAdministratorUsername, smokePassword);
                if (!string.IsNullOrWhiteSpace(LoginPreference.LoadRememberedUsername()) ||
                    !string.IsNullOrWhiteSpace(LoginPreference.LoadRememberedPassword()))
                    throw new InvalidOperationException("First-run opt-out retained a remembered username or password.");
                firstRunRemember.IsChecked = true;
                LoginPreference.ApplyRememberedCredentials(firstRunRemember.IsChecked == true,
                    UserSecurityService.DeveloperAdministratorUsername, smokePassword);
                if (LoginPreference.LoadRememberedUsername() != UserSecurityService.DeveloperAdministratorUsername ||
                    LoginPreference.LoadRememberedPassword() != smokePassword)
                    throw new InvalidOperationException("First-run opt-in did not persist the selected credentials.");
                firstRunRemember.IsChecked = false;
                LoginPreference.ApplyRememberedCredentials(firstRunRemember.IsChecked == true,
                    UserSecurityService.DeveloperAdministratorUsername, smokePassword);
                if (!string.IsNullOrWhiteSpace(LoginPreference.LoadRememberedUsername()) ||
                    !string.IsNullOrWhiteSpace(LoginPreference.LoadRememberedPassword()))
                    throw new InvalidOperationException("Disabling first-run credential remembering did not clear both values.");
                firstRunLogin.Close();
                firstRunLogin = null;

                UserSecurityService.CreateFirstAdministrator(
                    UserSecurityService.DeveloperAdministratorUsername,
                    UserSecurityService.DeveloperAdministratorDisplayName,
                    smokePassword);
                LoginPreference.SaveRememberedCredentials(UserSecurityService.DeveloperAdministratorUsername, smokePassword);
                AuthenticatedUserSession sessionBeforeLoginWindow = UserSecurityService.CurrentSession;

                login = new UserLoginWindow();
                TextBox username = FindLoginElement<TextBox>(login, "LocalLoginUsername");
                PasswordBox password = FindLoginElement<PasswordBox>(login, "LocalLoginPassword");
                CheckBox remember = FindLoginElement<CheckBox>(login, "RememberLoginCredentialsCheck");
                Grid shell = FindLoginElement<Grid>(login, "LocalLoginShell");
                Grid brand = FindLoginElement<Grid>(login, "LocalLoginBrandPanel");
                string protectedPassword = Database.GetSetting(LoginPreference.ProtectedPasswordSettingKey, "");
                if (login.WindowState != WindowState.Maximized || login.WindowStyle != WindowStyle.None ||
                    login.ResizeMode != ResizeMode.NoResize || login.FlowDirection != FlowDirection.RightToLeft)
                    throw new InvalidOperationException("The local-login page is not full-screen, borderless and right-to-left.");
                if (shell == null || shell.ColumnDefinitions.Count != 2 || brand == null || shell.ColumnDefinitions[1].Width.GridUnitType != GridUnitType.Star)
                    throw new InvalidOperationException("The full-screen login shell does not have its responsive branded split layout.");
                if (username == null || username.Text != UserSecurityService.DeveloperAdministratorUsername || remember?.IsChecked != true ||
                    password == null || password.Password != smokePassword || LoginPreference.LoadRememberedPassword() != smokePassword ||
                    !ReferenceEquals(sessionBeforeLoginWindow, UserSecurityService.CurrentSession))
                    throw new InvalidOperationException("The login page did not restore the opted-in credentials without automatically changing the login session.");
                if (string.IsNullOrWhiteSpace(protectedPassword) || protectedPassword == smokePassword ||
                    protectedPassword.IndexOf(smokePassword, StringComparison.Ordinal) >= 0 || Convert.FromBase64String(protectedPassword).Length == 0)
                    throw new InvalidOperationException("The remembered password is missing or was not stored as a protected DPAPI blob.");
                LoginPreference.ClearRememberedCredentials();
                if (!string.IsNullOrWhiteSpace(LoginPreference.LoadRememberedUsername()) ||
                    !string.IsNullOrWhiteSpace(Database.GetSetting(LoginPreference.ProtectedPasswordSettingKey, "")))
                    throw new InvalidOperationException("Opting out did not clear the remembered username and protected password.");
            }
            finally
            {
                try { firstRunLogin?.Close(); } catch { }
                try { login?.Close(); } catch { }
                if (Application.Current != null) Application.Current.MainWindow = originalMainWindow;
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); UserSecurityService.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }

        private static T FindLoginElement<T>(DependencyObject root, string name) where T : FrameworkElement
        {
            if (root is T match && string.Equals(match.Name, name, StringComparison.Ordinal)) return match;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
                if (child is DependencyObject dependency)
                {
                    T found = FindLoginElement<T>(dependency, name);
                    if (found != null) return found;
                }
            return null;
        }

        private static void RunPolicyMigrationRollback()
        {
            string original=Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");string backup=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeInvoicePolicy-*.db").First();string dir=Path.Combine(Database.DataDirectory,"v4-rollback");Directory.CreateDirectory(dir);File.Copy(backup,Path.Combine(dir,"invoices.db"));
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="ALTER TABLE Customers ADD COLUMN Details TEXT";q.ExecuteNonQuery();}
                bool failed=false;try{Database.Initialize();}catch(Exception){failed=true;}
                if(!failed)throw new InvalidOperationException("v4 rollback fixture unexpectedly succeeded.");
                using(var c=Database.Open())using(var q=c.CreateCommand())
                {
                    q.CommandText="PRAGMA table_info(Invoices)";using(var r=q.ExecuteReader())while(r.Read())if(Convert.ToString(r["name"])=="OptionsJson")throw new InvalidOperationException("Partial v4 DDL survived rollback.");
                    q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=3)throw new InvalidOperationException("v4 rollback advanced version.");
                }
            }finally{Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",original);Database.Initialize();}
        }
        private static void RunMigrationFailureTests(string backup,string parent)
        {
            foreach(var scenario in new[]{"bad-decimal","backup-failure","future-version"})
            {
                string dir=Path.Combine(parent,scenario);Directory.CreateDirectory(dir);File.Copy(backup,Path.Combine(dir,"invoices.db"));
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",dir);
                if(scenario=="backup-failure")File.WriteAllText(Path.Combine(dir,"Backups"),"block backup creation");
                else if(scenario=="future-version")using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="INSERT INTO SchemaMigrations VALUES(99,'future','future')";q.ExecuteNonQuery();}
                else using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="UPDATE Products SET BasketTareKgExact='invalid'";q.ExecuteNonQuery();}
                bool failed=false;try{Database.Initialize();}catch(Exception){failed=true;}
                if(!failed)throw new InvalidOperationException("Migration failure fixture unexpectedly succeeded: "+scenario);
                using(var c=Database.Open())using(var q=c.CreateCommand()) {q.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE name='CargoTypes'";if(Convert.ToInt32(q.ExecuteScalar())!=0)throw new InvalidOperationException("Failed migration left partial catalog.");q.CommandText="SELECT MAX(Version) FROM SchemaMigrations";if(Convert.ToInt32(q.ExecuteScalar())!=(scenario=="future-version"?99:2))throw new InvalidOperationException("Failed migration advanced schema version.");}
            }
            Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR",parent);
        }
        private static void RunLegacyMigrationSmokeTest()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string migrationDirectory = Path.Combine(Database.DataDirectory, "legacy-migration-smoke");
            Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", migrationDirectory);
            try
            {
                Directory.CreateDirectory(migrationDirectory);
                using (var connection = new SQLiteConnection("Data Source=" + Database.DbPath + ";Version=3;Pooling=False;"))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = @"
CREATE TABLE Invoices(
 Uid TEXT PRIMARY KEY, InvoiceNumber TEXT NOT NULL, IssueDate TEXT NOT NULL, CustomerId INTEGER,
 CustomerName TEXT NOT NULL, CustomerCode TEXT, CustomerPhone TEXT, DiscountAmount REAL NOT NULL,
 ExtraCost REAL NOT NULL, RoundingUnit REAL NOT NULL DEFAULT 0, RoundingDirection TEXT NOT NULL DEFAULT 'nearest',
 Notes TEXT, Status TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);
CREATE TABLE InvoiceLines(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL, SortOrder INTEGER NOT NULL,
 ProductName TEXT, BasketName TEXT, BasketCount INTEGER, GrossWeight REAL, TarePerBasket REAL,
 LossPercent REAL, NetWeight REAL, BillableNetWeight REAL, Price REAL, Amount REAL);
CREATE TABLE Payments(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, InvoiceUid TEXT NOT NULL, Method TEXT, Amount REAL,
 PaymentDate TEXT, Bank TEXT, TrackingCode TEXT, ChequeNumber TEXT, DueDate TEXT, Notes TEXT);
CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY, AppliedAt TEXT NOT NULL, Description TEXT NOT NULL);
CREATE TABLE Products(Id INTEGER PRIMARY KEY AUTOINCREMENT,Name TEXT NOT NULL,BasketName TEXT,BasketTareKg REAL NOT NULL DEFAULT 0,DefaultLossPercent REAL NOT NULL DEFAULT 0,DefaultPrice REAL NOT NULL DEFAULT 0);
INSERT INTO Products(Name,BasketName,BasketTareKg,DefaultLossPercent,DefaultPrice) VALUES('Legacy product','Same basket',0.5,2,100),('Legacy product','Same basket',0.6,3,200);
INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(1,'2026-01-01T00:00:00','legacy baseline');
INSERT INTO Invoices(Uid,InvoiceNumber,IssueDate,CustomerName,DiscountAmount,ExtraCost,RoundingUnit,RoundingDirection,Status,CreatedAt,UpdatedAt)
VALUES('legacy-smoke-uid','INV-LEGACY-00001','2026-01-01','Legacy smoke',0,0,0,'nearest','پیش‌نویس','2026-01-01T00:00:00','2026-01-01T00:00:00');
INSERT INTO InvoiceLines(InvoiceUid,SortOrder,ProductName,BasketName,BasketCount,GrossWeight,TarePerBasket,LossPercent,NetWeight,BillableNetWeight,Price,Amount)
VALUES('legacy-smoke-uid',0,'Legacy product','Legacy basket',1,0.3,0.1,0,0.2,0.2,0.1,0.02);";
                        command.ExecuteNonQuery();
                    }
                }

                Database.Initialize();
                var migrated = Database.LoadInvoiceByUid("legacy-smoke-uid");
                if (migrated == null || migrated.Lines.Count != 1 ||
                    migrated.Lines[0].GrossWeight != 0.3m ||
                    migrated.Lines[0].TarePerBasket != 0.1m ||
                    migrated.Lines[0].Amount != 0.02m)
                    throw new InvalidOperationException("Legacy schema decimal migration smoke test failed.");

                if(!migrated.Options.KindUnconfirmed)throw new InvalidOperationException("Legacy kind was guessed.");
                if(Catalog.Loads().Count!=1 || Catalog.Baskets().Count!=2 || Catalog.Baskets(Catalog.Loads()[0].Id).Count!=2 || migrated.Lines[0].BasketId.HasValue)
                    throw new InvalidOperationException("Catalog migration merged differing tares or changed historical references.");

                var migratedProducts=CatalogTransfer.Load("CargoBaskets");
                if(migratedProducts.Rows.Count!=2 || migratedProducts.Rows.Cast<System.Data.DataRow>().Any(row=>string.IsNullOrWhiteSpace(Convert.ToString(row["ProductName"])) || Convert.ToString(row["IsActive"])!="1"))
                    throw new InvalidOperationException("v6 did not backfill named active product combinations.");
                if(Catalog.Baskets().Any(basket=>basket.ColorHex!="#D8E1E8"))
                    throw new InvalidOperationException("v6 basket color default was not applied.");

                int coloredBasket=Catalog.SaveBasket("Orange color smoke basket",0.75m,null,"#E58A36");
                int citrus=Catalog.SaveCargo("Color smoke citrus",1m,1200m);
                Catalog.SaveProductCombination(citrus,coloredBasket,"تامسون صادراتی - سبد نارنجی");
                var selected=Catalog.Baskets(citrus).Single();
                if(selected.TareKg!=0.75m || selected.ColorHex!="#E58A36" || selected.ProductName!="تامسون صادراتی - سبد نارنجی")
                    throw new InvalidOperationException("Basket color, tare or registered product name was not loaded from the catalog.");

                var comboTable=new System.Data.DataTable();
                foreach(string column in new[]{"CargoName","BasketName","TareExact","ProductName","IsActive"})comboTable.Columns.Add(column);
                comboTable.Rows.Add("Color smoke citrus","Orange color smoke basket","0.75","ترکیب واردشده از پنل","1");
                var comboPlan=CatalogTransfer.Prepare(new[]{CatalogTransfer.Automatic("CargoBaskets",comboTable,"replace")});
                if(comboPlan.HasErrors)throw new InvalidOperationException("Product combination preview rejected valid registered references.");
                CatalogTransfer.Commit(comboPlan);
                if(Catalog.Baskets(citrus).Single().ProductName!="ترکیب واردشده از پنل")
                    throw new InvalidOperationException("Product combination registration did not persist.");

                var snapshotInvoice=new Invoice { InvoiceNumber=Database.ReserveNextInvoiceNumber(DateTime.Today),CustomerName="Catalog snapshot smoke",Status="پیش‌نویس" };
                snapshotInvoice.Lines.Add(new InvoiceLine {ProductName=selected.ProductName,BasketName=selected.Name,CargoId=citrus,BasketId=coloredBasket,BasketCount=2,GrossWeight=20m,TarePerBasket=selected.TareKg,LossPercent=0m,Price=100m});
                Database.SaveInvoice(snapshotInvoice);
                var basketEditorTable=CatalogTransfer.Load("Baskets");
                basketEditorTable.ExtendedProperties["UseStableIds"]=true;
                var basketEditorRow=basketEditorTable.Rows.Cast<System.Data.DataRow>().Single(row=>Convert.ToInt32(row["Id"],CultureInfo.InvariantCulture)==coloredBasket);
                basketEditorRow["TareExact"]="0.9";
                basketEditorRow["ColorHex"]="#30343B";
                var basketEditPlan=CatalogTransfer.Prepare(new[]{CatalogTransfer.Automatic("Baskets",basketEditorTable,"replace")});
                if(basketEditPlan.HasErrors)throw new InvalidOperationException("Stable-ID basket edit preview failed.");
                CatalogTransfer.Commit(basketEditPlan);
                var editedBasket=Catalog.BasketsForManagement().Single(basket=>basket.Id==coloredBasket);
                if(editedBasket.TareKg!=0.9m || editedBasket.ColorHex!="#30343B")
                    throw new InvalidOperationException("Basket weight/color edit did not update the existing basket record.");
                var snapshotReload=Database.LoadInvoiceByUid(snapshotInvoice.Uid);
                if(snapshotReload.Lines.Single().TarePerBasket!=0.75m)
                    throw new InvalidOperationException("Changing basket definition rewrote a saved invoice tare snapshot.");
                var catalogBackups=Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeCatalogMigration-*.db");
                if(catalogBackups.Length!=1)throw new InvalidOperationException("Catalog backup missing.");
                Database.Initialize();
                if(Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeCatalogMigration-*.db").Length!=1)throw new InvalidOperationException("Migration is not idempotent.");
                RunMigrationFailureTests(catalogBackups[0],migrationDirectory);
                var backups = Directory.Exists(DatabaseBackupService.BackupDirectory)
                    ? Directory.GetFiles(DatabaseBackupService.BackupDirectory, "BeforeDecimalMigration-*.db")
                    : new string[0];
                if (backups.Length == 0)
                    throw new InvalidOperationException("Legacy migration did not create its mandatory pre-migration backup.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Database.Initialize();
            }
        }
    }
}

