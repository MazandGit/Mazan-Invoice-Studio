using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>Stable semantic identifiers shared by operational registers.</summary>
    public static class CommonRegisterFieldIds
    {
        public const string EventDate = "COMMON.EVENT_DATE";
        public const string EventTime = "COMMON.EVENT_TIME";
        public const string OperationType = "COMMON.OPERATION_TYPE";
        public const string PartyCode = "COMMON.PARTY_CODE";
        public const string PartyName = "COMMON.PARTY_NAME";
        public const string Currency = "COMMON.CURRENCY";
    }

    /// <summary>
    /// Describes one column in a source register or a derived journal view. RegisterId is
    /// a stable field identity; it is never the row's primary key and does not store data.
    /// </summary>
    public sealed class RegisterColumnDefinition
    {
        public string RegisterId { get; internal set; } = "";
        public string RegisterCode { get; internal set; } = "";
        public string FieldKey { get; internal set; } = "";
        public string Title { get; internal set; } = "";
        public string DataType { get; internal set; } = "Text";
        public string CommonFieldId { get; internal set; } = "";
        public string SourceTable { get; internal set; } = "";
        public string SourceColumn { get; internal set; } = "";
        public string OperationFilter { get; internal set; } = "";
        public int JournalOrder { get; internal set; } = 10000;
        public bool JournalVisible { get; internal set; }
        public bool IsComputed { get; internal set; }
        public IReadOnlyList<string> Aliases { get; internal set; } = Array.Empty<string>();
    }

    /// <summary>
    /// A read-only, normalized projection of a source record. The source register remains
    /// authoritative; Fields only expose register-specific values alongside shared fields.
    /// </summary>
    public sealed class OperationalRegisterRecord
    {
        private readonly Dictionary<string, string> fields;

        internal OperationalRegisterRecord(string registerCode, string recordId, DateTime? eventDate,
            string eventTime, string operationType, string partyCode, string partyName, string currency,
            IDictionary<string, string> specificFields)
        {
            RegisterCode = registerCode ?? "";
            RecordId = recordId ?? "";
            EventDate = eventDate;
            EventTime = eventTime ?? "";
            OperationType = operationType ?? "";
            PartyCode = partyCode ?? "";
            PartyName = partyName ?? "";
            Currency = currency ?? "";
            fields = new Dictionary<string, string>(specificFields ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        }

        public string RegisterCode { get; }
        public string RecordId { get; }
        public DateTime? EventDate { get; }
        public string EventTime { get; }
        public string OperationType { get; }
        public string PartyCode { get; }
        public string PartyName { get; }
        public string Currency { get; }
        public IReadOnlyDictionary<string, string> Fields => new ReadOnlyDictionary<string, string>(fields);
        public string EventDateIso => EventDate.HasValue ? EventDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";

        public string GetField(string registerId)
        {
            string value;
            return !string.IsNullOrWhiteSpace(registerId) && fields.TryGetValue(registerId, out value) ? value ?? "" : "";
        }
    }

    /// <summary>
    /// Stable column contract for every database column plus the import and journal fields
    /// used by the weighbridge, basket, bank, invoice and related operational registers.
    /// </summary>
    public static class OperationalRegisterCatalog
    {
        private static readonly IReadOnlyList<RegisterColumnDefinition> definitions = BuildDefinitions();
        private static readonly Dictionary<string, RegisterColumnDefinition> byId =
            definitions.GroupBy(item => item.RegisterId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, RegisterColumnDefinition> byPhysicalColumn =
            definitions.Where(item => item.SourceTable.Length > 0 && item.SourceColumn.Length > 0 &&
                    !item.SourceColumn.Contains("[") && !item.SourceColumn.Contains("/"))
                .GroupBy(item => PhysicalKey(item.SourceTable, item.SourceColumn), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<RegisterColumnDefinition> Definitions => definitions;

        public static RegisterColumnDefinition Find(string registerId)
        {
            if (string.IsNullOrWhiteSpace(registerId)) return null;
            RegisterColumnDefinition definition;
            return byId.TryGetValue(registerId.Trim(), out definition) ? definition : null;
        }

        internal static RegisterColumnDefinition FindPhysicalColumn(string table, string column)
        {
            RegisterColumnDefinition definition;
            return byPhysicalColumn.TryGetValue(PhysicalKey(table, column), out definition) ? definition : null;
        }

        internal static RegisterColumnDefinition CreatePhysicalFallback(string table, string column, int ordinal)
        {
            string registerCode = RegisterCodeForTable(table);
            string fieldKey = ToFieldKey(column);
            if (HasFieldIdentity(registerCode, fieldKey))
            {
                string originalFieldKey = fieldKey;
                int suffix = 0;
                do
                {
                    fieldKey = "PHYSICAL_" + originalFieldKey +
                        (suffix == 0 ? "" : "_" + suffix.ToString(CultureInfo.InvariantCulture));
                    suffix++;
                }
                while (HasFieldIdentity(registerCode, fieldKey));
            }
            return Create(registerCode + "." + fieldKey, registerCode, fieldKey, column, "Text", "",
                table, column, "", 10000 + ordinal, false, false, new[] { column });
        }

        private static bool HasFieldIdentity(string registerCode, string fieldKey)
        {
            if (byId.ContainsKey(registerCode + "." + fieldKey)) return true;
            return definitions.Any(definition =>
                string.Equals(definition.RegisterCode, registerCode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(definition.FieldKey, fieldKey, StringComparison.OrdinalIgnoreCase));
        }

        public static OperationalRegisterRecord FromWeighbridge(WeighbridgeLedgerRecord row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            DateTime? eventDate = ParseEventDate(row.EventDateFA);
            return new OperationalRegisterRecord("WEIGH", row.RecordId, eventDate, row.EventTime,
                row.OperationDisplay, row.AccountCode, row.AccountDisplay, "ریال", new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["WEIGH.RECORD_ID"] = row.RecordId ?? "",
                    ["WEIGH.EVENT_DATE"] = row.EventDateFA ?? "",
                    ["WEIGH.CURRENCY"] = "ریال",
                    ["WEIGH.EVENT_TIME"] = row.EventTime ?? "",
                    ["WEIGH.OPERATION_DISPLAY"] = row.OperationDisplay ?? "",
                    ["WEIGH.ACCOUNT_CODE"] = row.AccountCode ?? "",
                    ["WEIGH.ACCOUNT_DISPLAY"] = row.AccountDisplay ?? "",
                    ["WEIGH.PRODUCT_GROUP_DISPLAY"] = row.ProductGroupDisplay ?? "",
                    ["WEIGH.PRODUCT_SUBGROUP_DISPLAY"] = row.ProductSubgroupDisplay ?? "",
                    ["WEIGH.PRODUCT_DISPLAY"] = row.ProductDisplay ?? "",
                    ["WEIGH.BASKET_TYPE_DISPLAY"] = row.BasketTypeDisplay ?? "",
                    ["WEIGH.BASKET_COUNT"] = row.BasketCount ?? "",
                    ["WEIGH.MANUAL_TARE_KG"] = row.ManualTareKg ?? "",
                    ["WEIGH.GROSS_WEIGHT_KG"] = row.GrossWeight ?? "",
                    ["WEIGH.AMOUNT_IRR"] = row.Amount ?? "",
                    ["WEIGH.VEHICLE_PLATE"] = row.VehiclePlate ?? "",
                    ["WEIGH.DESTINATION_CITY"] = row.DestinationCity ?? "",
                    ["WEIGH.TRANSPORT_COST_IRR"] = row.TransportCost ?? "",
                    ["WEIGH.CUMULATIVE_WEIGHT_KG"] = row.CumulativeOutboundWeight ?? "",
                    ["WEIGH.DESCRIPTION"] = row.Description ?? ""
                });
        }

        public static OperationalRegisterRecord FromBank(BankTransaction row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            return new OperationalRegisterRecord("BANK", row.TransactionId,
                row.TransactionDate.HasValue ? row.TransactionDate.Value.Date : (DateTime?)null,
                row.TransactionTime, row.OperationType, row.CustomerCode, row.CustomerName, row.Currency,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["BANK.TRANSACTION_ID"] = row.TransactionId ?? "",
                    ["BANK.DATE"] = row.TransactionDate.HasValue ? row.TransactionDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
                    ["BANK.TIME"] = row.TransactionTime ?? "",
                    ["BANK.OPERATION"] = row.OperationType ?? "",
                    ["BANK.ACCOUNT_CODE"] = row.CustomerCode ?? "",
                    ["BANK.ACCOUNT_NAME"] = row.CustomerName ?? "",
                    ["BANK.DIRECTION"] = row.Direction ?? "",
                    ["BANK.AMOUNT"] = row.Amount.ToString(CultureInfo.InvariantCulture),
                    ["BANK.CURRENCY"] = row.Currency ?? "",
                    ["BANK.BANK"] = row.Bank ?? "",
                    ["BANK.REFERENCE"] = row.Reference ?? "",
                    ["BANK.DESCRIPTION"] = row.Description ?? "",
                    ["BANK.CONFIRMATION_STATE"] = row.ConfirmationState ?? ""
                });
        }

        public static OperationalRegisterRecord FromBasket(BasketLedgerEntry row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            DateTime? eventDate = ParseEventDate(row.EventDateFA);
            return new OperationalRegisterRecord("BASKET", row.TransactionId, eventDate, row.EventTime,
                row.OperationType, row.AccountCode, row.AccountNameSnapshot, row.Currency,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["BASKET.TRANSACTION_ID"] = row.TransactionId ?? "",
                    ["BASKET.DATE"] = row.EventDateFA ?? "",
                    ["BASKET.TIME"] = row.EventTime ?? "",
                    ["BASKET.OPERATION"] = row.OperationType ?? "",
                    ["BASKET.ACCOUNT_CODE"] = row.AccountCode ?? "",
                    ["BASKET.ACCOUNT_NAME"] = row.AccountNameSnapshot ?? "",
                    ["BASKET.BASKET_NAME"] = row.BasketNameSnapshot ?? "",
                    ["BASKET.QUANTITY"] = row.QuantityExact ?? "",
                    ["BASKET.QUANTITY_UNIT"] = row.QuantityUnit ?? "",
                    ["BASKET.AMOUNT"] = row.AmountExact ?? "",
                    ["BASKET.CURRENCY"] = row.Currency ?? "",
                    ["BASKET.REFERENCE"] = row.Reference ?? "",
                    ["BASKET.DESCRIPTION"] = row.Description ?? ""
                });
        }

        public static OperationalRegisterRecord FromInvoice(Invoice row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            string kind = row.Options == null ? "" : row.Options.Kind ?? "";
            string operation = kind == "purchase" ? "خرید" : kind == "sale" ? "فروش" : "";
            return new OperationalRegisterRecord("INVOICE", row.Uid, row.IssueDate.Date, "", operation,
                row.CustomerCode, row.CustomerName, row.Options == null ? "" : row.Options.Currency,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["INVOICE.UID"] = row.Uid ?? "",
                    ["INVOICE.NUMBER"] = row.InvoiceNumber ?? "",
                    ["INVOICE.DATE"] = row.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["INVOICE.OPERATION"] = operation,
                    ["INVOICE.PARTY_CODE"] = row.CustomerCode ?? "",
                    ["INVOICE.PARTY_NAME"] = row.CustomerName ?? "",
                    ["INVOICE.CURRENCY"] = row.Options == null ? "" : row.Options.Currency ?? "",
                    ["INVOICE.STATUS"] = row.Status ?? ""
                });
        }

        public static OperationalRegisterRecord FromMiscellaneousPurchase(MiscellaneousPurchaseDocument row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            return new OperationalRegisterRecord("MISC_PURCHASE", row.Uid, row.IssueDate.Date, "", "خرید متفرقه",
                row.CustomerCode, row.CustomerNameSnapshot, row.Currency,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["MISC_PURCHASE.UID"] = row.Uid ?? "",
                    ["MISC_PURCHASE.NUMBER"] = row.DocumentNumber ?? "",
                    ["MISC_PURCHASE.DATE"] = row.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["MISC_PURCHASE.OPERATION"] = "خرید متفرقه",
                    ["MISC_PURCHASE.PARTY_CODE"] = row.CustomerCode ?? "",
                    ["MISC_PURCHASE.PARTY_NAME"] = row.CustomerNameSnapshot ?? "",
                    ["MISC_PURCHASE.CURRENCY"] = row.Currency ?? "",
                    ["MISC_PURCHASE.STATUS"] = row.Status ?? ""
                });
        }

        /// <summary>
        /// Applies persisted journal order and visibility metadata. Unknown/future columns
        /// remain visible at the end rather than being dropped.
        /// </summary>
        public static void ApplyJournalColumnOrder(DataTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var visibility = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT RegisterId,JournalOrder,JournalVisible FROM RegisterColumns WHERE RegisterCode='JOURNAL'";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                        {
                            string registerId = reader.GetString(0);
                            order[registerId] = reader.GetInt32(1);
                            visibility[registerId] = reader.GetInt32(2) != 0;
                        }
                }
            }
            catch (SQLiteException) { return; }

            var columns = table.Columns.Cast<DataColumn>()
                .Select((column, index) => new
                {
                    Column = column,
                    Index = index,
                    RegisterId = Convert.ToString(column.ExtendedProperties["RegisterId"], CultureInfo.InvariantCulture) ?? ""
                })
                .OrderBy(item => order.ContainsKey(item.RegisterId) ? order[item.RegisterId] : 20000 + item.Index)
                .ThenBy(item => item.Index)
                .Select(item => item.Column).ToList();
            foreach (DataColumn column in columns)
            {
                string registerId = Convert.ToString(column.ExtendedProperties["RegisterId"], CultureInfo.InvariantCulture) ?? "";
                column.ExtendedProperties["JournalVisible"] = !visibility.TryGetValue(registerId, out bool isVisible) || isVisible;
            }
            for (int index = 0; index < columns.Count; index++) columns[index].SetOrdinal(index);
        }

        internal static void EnsureSchemaColumns(SQLiteConnection connection, SQLiteTransaction transaction, string appliedAt)
        {
            var tables = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
                using (var reader = command.ExecuteReader()) while (reader.Read()) tables.Add(reader.GetString(0));
            }

            foreach (string table in tables)
            {
                int ordinal = 0;
                var physicalColumns = new List<string>();
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "PRAGMA table_info(\"" + table.Replace("\"", "\"\"") + "\")";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) physicalColumns.Add(Convert.ToString(reader["name"], CultureInfo.InvariantCulture));
                }
                foreach (string column in physicalColumns)
                {
                    RegisterColumnDefinition definition = FindPhysicalColumn(table, column) ?? CreatePhysicalFallback(table, column, ordinal);
                    InsertDefinition(connection, transaction, definition, appliedAt);
                    ordinal++;
                }
            }

            foreach (RegisterColumnDefinition definition in definitions)
                InsertDefinition(connection, transaction, definition, appliedAt);
        }

        internal static void InsertDefinition(SQLiteConnection connection, SQLiteTransaction transaction,
            RegisterColumnDefinition definition, string appliedAt)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT OR IGNORE INTO RegisterColumns
(RegisterId,RegisterCode,FieldKey,Title,DataType,CommonFieldId,SourceTable,SourceColumn,OperationFilter,
JournalOrder,JournalVisible,IsComputed,CreatedAt,UpdatedAt)
VALUES(@id,@code,@key,@title,@type,@common,@table,@column,@operation,@order,@visible,@computed,@now,@now)";
                command.Parameters.AddWithValue("@id", definition.RegisterId);
                command.Parameters.AddWithValue("@code", definition.RegisterCode);
                command.Parameters.AddWithValue("@key", definition.FieldKey);
                command.Parameters.AddWithValue("@title", definition.Title);
                command.Parameters.AddWithValue("@type", definition.DataType);
                command.Parameters.AddWithValue("@common", definition.CommonFieldId);
                command.Parameters.AddWithValue("@table", definition.SourceTable);
                command.Parameters.AddWithValue("@column", definition.SourceColumn);
                command.Parameters.AddWithValue("@operation", definition.OperationFilter);
                command.Parameters.AddWithValue("@order", definition.JournalOrder);
                command.Parameters.AddWithValue("@visible", definition.JournalVisible ? 1 : 0);
                command.Parameters.AddWithValue("@computed", definition.IsComputed ? 1 : 0);
                command.Parameters.AddWithValue("@now", appliedAt);
                command.ExecuteNonQuery();
            }

            foreach (string alias in definition.Aliases ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(alias)) continue;
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "INSERT OR IGNORE INTO RegisterColumnAliases(RegisterId,Alias,NormalizedAlias) VALUES(@id,@alias,@normalized)";
                    command.Parameters.AddWithValue("@id", definition.RegisterId);
                    command.Parameters.AddWithValue("@alias", alias.Trim());
                    command.Parameters.AddWithValue("@normalized", WeighbridgeColumnCatalog.NormalizeHeader(alias));
                    command.ExecuteNonQuery();
                }
            }
        }

        internal static string RegisterCodeForTable(string table)
        {
            switch (table ?? "")
            {
                case "WeighbridgeRows": return "WEIGH";
                case "BankTransactions": return "BANK";
                case "BankTransactionAllocations": return "BANK_ALLOCATION";
                case "BasketTransactions": return "BASKET";
                case "Invoices": return "INVOICE";
                case "InvoiceLines": return "INVOICE_LINE";
                case "Payments": return "INVOICE_PAYMENT";
                case "MiscellaneousPurchaseDocuments": return "MISC_PURCHASE";
                case "MiscellaneousPurchaseLines": return "MISC_PURCHASE_LINE";
                case "MiscellaneousPurchasePayments": return "MISC_PURCHASE_PAYMENT";
                case "MiscPurchaseBankAllocations": return "MISC_BANK_ALLOCATION";
                case "Customers": return "PARTY";
                case "Products": return "PRODUCT";
                case "Baskets": return "BASKET_CATALOG";
                case "EmployeeWorkGroups": return "EMPLOYEE_GROUP";
                case "EmployeeWorkEntries": return "EMPLOYEE_WORK";
                case "EmployeeLedgerPayments": return "EMPLOYEE_PAYMENT";
                case "Employees": return "EMPLOYEE";
                default: return ToFieldKey(table);
            }
        }

        private static IReadOnlyList<RegisterColumnDefinition> BuildDefinitions()
        {
            var result = new List<RegisterColumnDefinition>();
            foreach (WeighbridgeColumnDefinition field in WeighbridgeColumnCatalog.Definitions)
            {
                string tableColumn = WeighbridgeSourceColumn(field.Key);
                string source = tableColumn.Length == 0 ? "PayloadJson[" + field.Key + "]" : tableColumn;
                result.Add(Create(field.Key, "WEIGH", FieldKeyFromId(field.Key), field.Title, field.DataType,
                    CommonField(field.Key), "WeighbridgeRows", source, field.OperationFilter,
                    2000 + field.PrintOrder, false, field.Computed, field.Aliases));
            }
            result.Add(Create("WEIGH.CURRENCY", "WEIGH", "CURRENCY", "واحد پول", "Code",
                CommonRegisterFieldIds.Currency, "WeighbridgeRows", "Derived/Currency", "", 10000,
                false, true, new[] { "WEIGH.CURRENCY", "واحد پول" }));

            foreach (KeyValuePair<string, string> field in BankTransactionImportWizard.MappingTargets)
            {
                string key = field.Key;
                result.Add(Create(key, "BANK", FieldKeyFromId(key), field.Value, "Text", CommonField(key),
                    "BankTransactions", BankSourceColumn(key), "", 3000, false, false, new[] { key, field.Value }));
            }
            foreach (KeyValuePair<string, string> field in BasketTransactionImportWizard.MappingTargets)
            {
                string key = field.Key;
                result.Add(Create(key, "BASKET", FieldKeyFromId(key), field.Value, "Text", CommonField(key),
                    "BasketTransactions", BasketSourceColumn(key), "", 4000, false, false, new[] { key, field.Value }));
            }

            Add(result, "INVOICE.UID", "INVOICE", "شناسه", "شناسه یکتا", "Text", "Invoices", "Uid", "", false);
            Add(result, "INVOICE.NUMBER", "INVOICE", "شماره", "شماره سند", "Text", "Invoices", "InvoiceNumber", "", false);
            Add(result, "INVOICE.DATE", "INVOICE", "تاریخ", "تاریخ", "Date", "Invoices", "IssueDate", CommonRegisterFieldIds.EventDate, false);
            Add(result, "INVOICE.OPERATION", "INVOICE", "نوع عملیات", "نوع خرید/فروش", "Code", "Invoices", "OptionsJson[Kind]", CommonRegisterFieldIds.OperationType, false);
            Add(result, "INVOICE.PARTY_CODE", "INVOICE", "کد طرف حساب", "کد طرف حساب", "Code", "Invoices", "CustomerCode", CommonRegisterFieldIds.PartyCode, false);
            Add(result, "INVOICE.PARTY_NAME", "INVOICE", "نام طرف حساب", "طرف حساب", "Text", "Invoices", "CustomerName", CommonRegisterFieldIds.PartyName, false);
            Add(result, "INVOICE.CURRENCY", "INVOICE", "واحد پول", "واحد پول", "Code", "Invoices", "OptionsJson[Currency]", CommonRegisterFieldIds.Currency, false);
            Add(result, "INVOICE.STATUS", "INVOICE", "وضعیت", "وضعیت", "Code", "Invoices", "Status", "", false);
            Add(result, "INVOICE_LINE.LINE_UID", "INVOICE_LINE", "شناسه قلم", "شناسه یکتای قلم", "Text", "InvoiceLines", "LineUid", "", false);
            Add(result, "INVOICE_LINE.GROSS_WEIGHT", "INVOICE_LINE", "وزن ناخالص", "وزن ناخالص (kg)", "Decimal", "InvoiceLines", "GrossWeightExact", "", false);
            Add(result, "INVOICE_LINE.WEIGHBRIDGE_RECORD_ID", "INVOICE_LINE", "شناسه ردیف باسکول", "منبع باسکول", "Text", "InvoiceLines", "WeighbridgeRecordId", "", false);
            Add(result, "INVOICE_PAYMENT.EVIDENCE_KEY", "INVOICE_PAYMENT", "شناسه پرداخت", "شناسه پرداخت", "Text", "Payments", "EvidenceKey", "", false);
            Add(result, "BANK_ALLOCATION.ID", "BANK_ALLOCATION", "شناسه تخصیص", "شناسه تخصیص بانکی", "Integer", "BankTransactionAllocations", "Id", "", false);
            Add(result, "MISC_PURCHASE.UID", "MISC_PURCHASE", "شناسه", "شناسه یکتا", "Text", "MiscellaneousPurchaseDocuments", "Uid", "", false);
            Add(result, "MISC_PURCHASE.NUMBER", "MISC_PURCHASE", "شماره", "شماره سند", "Text", "MiscellaneousPurchaseDocuments", "DocumentNumber", "", false);
            Add(result, "MISC_PURCHASE.DATE", "MISC_PURCHASE", "تاریخ", "تاریخ", "Date", "MiscellaneousPurchaseDocuments", "IssueDate", CommonRegisterFieldIds.EventDate, false);
            result.Add(Create("MISC_PURCHASE.OPERATION", "MISC_PURCHASE", "OPERATION", "نوع عملیات", "Code",
                CommonRegisterFieldIds.OperationType, "MiscellaneousPurchaseDocuments", "Derived/OperationType", "",
                10000, false, true, new[] { "MISC_PURCHASE.OPERATION", "نوع عملیات" }));
            Add(result, "MISC_PURCHASE.PARTY_CODE", "MISC_PURCHASE", "کد طرف حساب", "کد طرف حساب", "Code", "MiscellaneousPurchaseDocuments", "CustomerCode", CommonRegisterFieldIds.PartyCode, false);
            Add(result, "MISC_PURCHASE.PARTY_NAME", "MISC_PURCHASE", "نام طرف حساب", "طرف حساب", "Text", "MiscellaneousPurchaseDocuments", "CustomerNameSnapshot", CommonRegisterFieldIds.PartyName, false);
            Add(result, "MISC_PURCHASE.CURRENCY", "MISC_PURCHASE", "واحد پول", "واحد پول", "Code", "MiscellaneousPurchaseDocuments", "Currency", CommonRegisterFieldIds.Currency, false);
            Add(result, "MISC_PURCHASE.STATUS", "MISC_PURCHASE", "وضعیت", "وضعیت", "Code", "MiscellaneousPurchaseDocuments", "Status", "", false);
            Add(result, "MISC_PURCHASE_PAYMENT.ID", "MISC_PURCHASE_PAYMENT", "شناسه پرداخت", "شناسه پرداخت", "Integer", "MiscellaneousPurchasePayments", "Id", "", false);
            Add(result, "MISC_BANK_ALLOCATION.ID", "MISC_BANK_ALLOCATION", "شناسه تخصیص", "شناسه تخصیص بانکی", "Integer", "MiscPurchaseBankAllocations", "Id", "", false);

            AddJournal(result, "DATE", "تاریخ", "Date", 10, true);
            AddJournal(result, "DOCUMENT_NUMBER", "شماره سند", "Text", 20, true);
            AddJournal(result, "PARTY_CODE", "کد حساب", "Code", 30, true);
            AddJournal(result, "PARTY_NAME", "طرف حساب", "Text", 40, true);
            AddJournal(result, "EVENT", "رویداد", "Text", 50, true);
            AddJournal(result, "DESCRIPTION", "شرح", "Text", 60, true);
            AddJournal(result, "CURRENCY", "واحد پول", "Code", 70, true);
            AddJournal(result, "STATUS", "وضعیت", "Code", 80, true);
            AddJournal(result, "DEBIT", "بدهکار", "Currency", 90, true);
            AddJournal(result, "CREDIT", "بستانکار", "Currency", 100, true);
            AddJournal(result, "PENDING", "مبلغ در انتظار", "Currency", 110, true);
            AddJournal(result, "REGISTER_ID", "شناسه رجیستر مبدأ", "Code", 120, false);
            AddJournal(result, "SOURCE_RECORD_ID", "شناسه رکورد مبدأ", "Text", 130, false);
            AddJournal(result, "SOURCE_PARENT_REGISTER_ID", "شناسه رجیستر والد", "Code", 140, false);
            AddJournal(result, "SOURCE_PARENT_RECORD_ID", "شناسه رکورد والد", "Text", 150, false);
            AddJournal(result, "JOURNAL_ROW_ID", "شناسه نوع رویداد روزنامه", "Code", 160, false);
            AddJournal(result, "DOCUMENT_UID", "شناسه سند", "Text", 170, false);
            AddJournal(result, "SORT_DATE", "تاریخ مرتب‌سازی", "Date", 180, false);

            return result.GroupBy(item => item.RegisterId, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToList().AsReadOnly();
        }

        private static void Add(List<RegisterColumnDefinition> result, string id, string code, string key,
            string title, string type, string table, string column, string common, bool visible)
        {
            result.Add(Create(id, code, key, title, type, common, table, column, "", 10000, visible, false,
                new[] { id, title, column }));
        }

        private static void AddJournal(List<RegisterColumnDefinition> result, string key, string title,
            string type, int order, bool visible)
        {
            string id = "JOURNAL." + key;
            string common = key == "DATE" ? CommonRegisterFieldIds.EventDate :
                key == "PARTY_CODE" ? CommonRegisterFieldIds.PartyCode :
                key == "PARTY_NAME" ? CommonRegisterFieldIds.PartyName :
                key == "CURRENCY" ? CommonRegisterFieldIds.Currency : "";
            result.Add(Create(id, "JOURNAL", key, title, type, common, "PaymentJournal", key,
                "", order, visible, false, new[] { id, title }));
        }

        private static RegisterColumnDefinition Create(string id, string code, string key, string title,
            string type, string common, string table, string column, string operation, int order,
            bool visible, bool computed, IEnumerable<string> aliases)
        {
            return new RegisterColumnDefinition
            {
                RegisterId = id ?? "", RegisterCode = code ?? "", FieldKey = key ?? "", Title = title ?? "",
                DataType = string.IsNullOrWhiteSpace(type) ? "Text" : type,
                CommonFieldId = common ?? "", SourceTable = table ?? "", SourceColumn = column ?? "",
                OperationFilter = operation ?? "", JournalOrder = order, JournalVisible = visible,
                IsComputed = computed,
                Aliases = (aliases ?? Enumerable.Empty<string>()).Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.Ordinal).ToList().AsReadOnly()
            };
        }

        private static string WeighbridgeSourceColumn(string id)
        {
            switch (id)
            {
                case "WEIGH.RECORD_ID": return "RecordID";
                case "WEIGH.EVENT_DATE": return "EventDateFA";
                case "WEIGH.EVENT_TIME": return "EventTime";
                case "WEIGH.OPERATION_DISPLAY": return "OperationDisplay";
                case "WEIGH.ACCOUNT_CODE": return "AccountCode";
                case "WEIGH.ACCOUNT_DISPLAY": return "AccountDisplay";
                case "WEIGH.PRODUCT_DISPLAY": return "ProductDisplay";
                case "WEIGH.BASKET_COUNT": return "BasketCountExact";
                case "WEIGH.GROSS_WEIGHT_KG": return "GrossWeightExact";
                case "WEIGH.STATUS": return "WorkflowStatus";
                default: return "";
            }
        }

        private static string BankSourceColumn(string id)
        {
            switch (id)
            {
                case "BANK.DATE": return "TransactionDate";
                case "BANK.TIME": return "TransactionTime";
                case "BANK.OPERATION": return "OperationType";
                case "BANK.ACCOUNT_CODE": return "CustomerCode";
                case "BANK.ACCOUNT_NAME": return "CustomerName";
                case "BANK.GROUP": return "GroupName";
                case "BANK.SUBGROUP": return "SubgroupName";
                case "BANK.EXTERNAL_ID": return "ExternalTransactionId";
                case "BANK.BANK": return "Bank";
                case "BANK.CURRENCY": return "Currency";
                case "BANK.AMOUNT": return "AmountExact";
                case "BANK.DIRECTION": return "Direction";
                case "BANK.DEPOSIT": return "DepositExact";
                case "BANK.WITHDRAWAL": return "WithdrawalExact";
                case "BANK.BALANCE": return "SourceBalanceExact";
                case "BANK.REFERENCE": return "Reference";
                case "BANK.DESCRIPTION": return "Description";
                case "BANK.CONFIRMATION_STATE": return "ConfirmationState";
                case "BANK.SOURCE_ROW": return "SourceRowNumber";
                case "BANK.EXTRA": return "Description[extra-fields]";
                default: return "";
            }
        }

        private static string BasketSourceColumn(string id)
        {
            switch (id)
            {
                case "BASKET.DATE": return "EventDateFA";
                case "BASKET.TIME": return "EventTime";
                case "BASKET.SOURCE_ROW": return "SourceRowNumber";
                case "BASKET.EXTERNAL_ID": return "ExternalTransactionId";
                case "BASKET.OPERATION": return "OperationType";
                case "BASKET.ACCOUNT_CODE": return "AccountCode";
                case "BASKET.ACCOUNT_NAME": return "AccountNameSnapshot";
                case "BASKET.BASKET_NAME": return "BasketNameSnapshot";
                case "BASKET.QUANTITY": return "QuantityExact";
                case "BASKET.QUANTITY_UNIT": return "QuantityUnit";
                case "BASKET.AMOUNT": return "AmountExact";
                case "BASKET.UNIT_PRICE": return "UnitPriceExact";
                case "BASKET.DEPOSIT": return "DepositExact";
                case "BASKET.PURCHASE": return "PurchaseExact";
                case "BASKET.SOURCE_BALANCE": return "SourceBalanceExact";
                case "BASKET.CURRENCY": return "Currency";
                case "BASKET.REFERENCE": return "Reference";
                case "BASKET.DESCRIPTION": return "Description";
                case "BASKET.EXTRA_FIELD": return "ExtraFieldsJson";
                default: return "";
            }
        }

        private static string CommonField(string id)
        {
            switch (id ?? "")
            {
                case "WEIGH.EVENT_DATE": case "BANK.DATE": case "BASKET.DATE":
                case "INVOICE.DATE": case "MISC_PURCHASE.DATE": return CommonRegisterFieldIds.EventDate;
                case "WEIGH.EVENT_TIME": case "BANK.TIME": case "BASKET.TIME": return CommonRegisterFieldIds.EventTime;
                case "WEIGH.OPERATION_DISPLAY": case "BANK.OPERATION": case "BASKET.OPERATION":
                case "INVOICE.OPERATION": case "MISC_PURCHASE.OPERATION": return CommonRegisterFieldIds.OperationType;
                case "WEIGH.ACCOUNT_CODE": case "BANK.ACCOUNT_CODE": case "BASKET.ACCOUNT_CODE":
                case "INVOICE.PARTY_CODE": case "MISC_PURCHASE.PARTY_CODE": return CommonRegisterFieldIds.PartyCode;
                case "WEIGH.ACCOUNT_DISPLAY": case "BANK.ACCOUNT_NAME": case "BASKET.ACCOUNT_NAME":
                case "INVOICE.PARTY_NAME": case "MISC_PURCHASE.PARTY_NAME": return CommonRegisterFieldIds.PartyName;
                case "WEIGH.CURRENCY": case "BANK.CURRENCY": case "BASKET.CURRENCY": case "INVOICE.CURRENCY": case "MISC_PURCHASE.CURRENCY":
                    return CommonRegisterFieldIds.Currency;
                default: return "";
            }
        }

        private static string FieldKeyFromId(string id)
        {
            int separator = (id ?? "").IndexOf('.');
            return separator < 0 ? id ?? "" : id.Substring(separator + 1);
        }

        private static string RegisterCode(string id)
        {
            int separator = (id ?? "").IndexOf('.');
            return separator < 0 ? "" : id.Substring(0, separator);
        }

        private static string ToFieldKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "UNKNOWN";
            var chars = new List<char>();
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (char.IsLetterOrDigit(character))
                {
                    if (index > 0 && char.IsUpper(character) && char.IsLower(value[index - 1]) && chars.Count > 0 && chars[chars.Count - 1] != '_')
                        chars.Add('_');
                    chars.Add(char.ToUpperInvariant(character));
                }
                else if (chars.Count > 0 && chars[chars.Count - 1] != '_') chars.Add('_');
            }
            string result = new string(chars.ToArray()).Trim('_');
            return result.Length == 0 ? "UNKNOWN" : result;
        }

        private static DateTime? ParseEventDate(string value)
        {
            if (DateTime.TryParseExact(value ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime isoDate)) return isoDate.Date;
            return JalaliDate.TryParse(value, DateTime.Today, out DateTime jalaliDate)
                ? jalaliDate.Date : (DateTime?)null;
        }

        private static string PhysicalKey(string table, string column) => (table ?? "") + "\u001f" + (column ?? "");
    }
}
