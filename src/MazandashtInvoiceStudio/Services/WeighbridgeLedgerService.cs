using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    public sealed class WeighbridgeLedgerEntry
    {
        public string EventDateFA { get; set; }
        public string EventTime { get; set; }
        public string OperationDisplay { get; set; }
        public string AccountCode { get; set; }
        public string AccountDisplay { get; set; }
        public string ProductGroupDisplay { get; set; }
        public string ProductSubgroupDisplay { get; set; }
        public string ProductDisplay { get; set; }
        public string BasketTypeDisplay { get; set; }
        public string BasketCount { get; set; }
        public string ManualTareKg { get; set; }
        public string GrossWeight { get; set; }
        public string Amount { get; set; }
        public string VehiclePlate { get; set; }
        public string DriverName { get; set; }
        public string DriverPhone { get; set; }
        public string DestinationCity { get; set; }
        public string TransportCost { get; set; }
        public string Description { get; set; }
        public IDictionary<string, string> ExtraFields { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class WeighbridgeLedgerRecord
    {
        public string RecordId { get; set; }
        public string EventDateFA { get; set; }
        public string EventTime { get; set; }
        public string OperationDisplay { get; set; }
        public string DirectionDisplay => OperationDisplay == "فروش" ? "خروجی" : OperationDisplay == "خرید" ? "ورودی" : "";
        public string AccountCode { get; set; }
        public string AccountDisplay { get; set; }
        public string ProductGroupDisplay { get; set; }
        public string ProductSubgroupDisplay { get; set; }
        public string ProductDisplay { get; set; }
        public string BasketTypeDisplay { get; set; }
        public string BasketCount { get; set; }
        public string ManualTareKg { get; set; }
        public string GrossWeight { get; set; }
        public string Amount { get; set; }
        public string VehiclePlate { get; set; }
        public string DriverName { get; set; }
        public string DriverPhone { get; set; }
        public string DestinationCity { get; set; }
        public string CumulativeOutboundWeight { get; set; }
        public string TransportCost { get; set; }
        public string Description { get; set; }
        public string WorkflowStatus { get; set; }
        public string InvoiceUid { get; set; }
        public string InvoiceNumber { get; set; }
        public bool HasSettlementImage { get; set; }
        public string PayloadHash { get; set; }
        public IDictionary<string, string> ExtraFields { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string InvoiceSelectionLabel => string.Join(" · ", new[]
        {
            EventDateFA,
            EventTime,
            OperationDisplay,
            AccountDisplay,
            ProductDisplay,
            string.IsNullOrWhiteSpace(VehiclePlate) ? "" : "پلاک " + VehiclePlate,
            string.IsNullOrWhiteSpace(DriverName) ? "" : "راننده " + DriverName,
            string.IsNullOrWhiteSpace(DriverPhone) ? "" : "موبایل " + DriverPhone,
            string.IsNullOrWhiteSpace(DestinationCity) ? "" : "مقصد " + DestinationCity,
            (string.IsNullOrWhiteSpace(BasketTypeDisplay) ? "نوع سبد ثبت‌نشده" : "سبد حمل " + BasketTypeDisplay) +
                " · تعداد " + BasketCount + " · تارهٔ دستی " + (string.IsNullOrWhiteSpace(ManualTareKg) ? "ثبت‌نشده" : ManualTareKg + " kg") +
                " · وزن " + GrossWeight + " کیلو",
            string.IsNullOrWhiteSpace(InvoiceUid) ? WorkflowStatus : "پیوند همین فاکتور"
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    /// <summary>
    /// Read-only operational ledger projection and manual-entry boundary. Manual writes
    /// reuse the same v11 row/audit transaction as workbook imports.
    /// </summary>
    public static class WeighbridgeLedgerService
    {
        public static List<WeighbridgeLedgerRecord> LoadRows()
        {
            UserSecurityService.Demand(AppPermission.ViewWeighbridgeLedger);
            var rows = new List<WeighbridgeLedgerRecord>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT RecordID,EventDateFA,EventTime,OperationDisplay,AccountCode,AccountDisplay,
ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash,WorkflowStatus,InvoiceUid,
EXISTS(SELECT 1 FROM EvidenceAttachments e WHERE e.OwnerType='WEIGHBRIDGE' AND e.OwnerId=WeighbridgeRows.RecordID AND e.AttachmentKind='SETTLEMENT'),
COALESCE((SELECT InvoiceNumber FROM Invoices WHERE Uid=WeighbridgeRows.InvoiceUid),'')
FROM WeighbridgeRows ORDER BY EventDateFA,EventTime,RecordID";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        Dictionary<string, string> payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(9), reader.GetString(10));
                        rows.Add(new WeighbridgeLedgerRecord
                        {
                            RecordId = reader.GetString(0),
                            EventDateFA = reader.GetString(1),
                            EventTime = reader.GetString(2),
                            OperationDisplay = reader.GetString(3),
                            AccountCode = reader.GetString(4),
                            AccountDisplay = reader.GetString(5),
                            ProductDisplay = reader.GetString(6),
                            BasketTypeDisplay = Value(payload, "WEIGH.BASKET_TYPE_DISPLAY"),
                            BasketCount = reader.GetString(7),
                            ManualTareKg = Value(payload, "WEIGH.MANUAL_TARE_KG"),
                            GrossWeight = reader.GetString(8),
                            Amount = Value(payload, "WEIGH.AMOUNT_IRR"),
                            ProductGroupDisplay = Value(payload, "WEIGH.PRODUCT_GROUP_DISPLAY"),
                            ProductSubgroupDisplay = Value(payload, "WEIGH.PRODUCT_SUBGROUP_DISPLAY"),
                            VehiclePlate = Value(payload, "WEIGH.VEHICLE_PLATE"),
                            DriverName = Value(payload, "WEIGH.DRIVER_NAME"),
                            DriverPhone = Value(payload, "WEIGH.DRIVER_PHONE"),
                            DestinationCity = Value(payload, "WEIGH.DESTINATION_CITY"),
                            TransportCost = Value(payload, "WEIGH.TRANSPORT_COST_IRR"),
                            Description = Value(payload, "WEIGH.DESCRIPTION"),
                            ExtraFields = ExtraValues(payload),
                            PayloadHash = reader.GetString(10),
                            WorkflowStatus = reader.GetString(11),
                            InvoiceUid = reader.IsDBNull(12) ? "" : reader.GetString(12),
                            HasSettlementImage = Convert.ToInt32(reader[13], CultureInfo.InvariantCulture) == 1,
                            InvoiceNumber = reader.GetString(14)
                        });
                    }
                }
            }

            decimal cumulative = 0m;
            foreach (WeighbridgeLedgerRecord row in rows)
            {
                if (row.OperationDisplay != "فروش") continue;
                cumulative += decimal.Parse(row.GrossWeight, NumberStyles.Number, CultureInfo.InvariantCulture);
                row.CumulativeOutboundWeight = cumulative.ToString("0.############################", CultureInfo.InvariantCulture);
            }
            return rows.OrderByDescending(row => row.EventDateFA, StringComparer.Ordinal)
                .ThenByDescending(row => row.EventTime, StringComparer.Ordinal)
                .ThenByDescending(row => row.RecordId, StringComparer.Ordinal).ToList();
        }

        public static string SaveManual(WeighbridgeLedgerEntry entry)
        {
            return WeighbridgeImportService.SaveManualEntry(entry);
        }

        public static string SaveManual(WeighbridgeLedgerEntry entry, out string recordId)
        {
            return WeighbridgeImportService.SaveManualEntry(entry, out recordId);
        }

        private static IDictionary<string, string> ExtraValues(IDictionary<string, string> payload)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (payload == null) return result;
            foreach (KeyValuePair<string, string> field in payload)
                if (field.Key.StartsWith("EXTRA:", StringComparison.Ordinal))
                    result[field.Key.Substring("EXTRA:".Length)] = field.Value ?? "";
            return result;
        }

        private static string Value(IDictionary<string, string> payload, string key)
        {
            string value;
            return payload != null && payload.TryGetValue(key, out value) ? value ?? "" : "";
        }
    }
}
