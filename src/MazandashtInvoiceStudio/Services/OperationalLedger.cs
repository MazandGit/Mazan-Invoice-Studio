using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ProductVolume
    {
        internal string InvoiceUid, ProductName, BasketName;
        internal decimal Gross, WeightBeforeLoss, Net, Loss;
        internal long Baskets;
    }

    internal sealed class OperationalSnapshot
    {
        internal readonly List<Invoice> Invoices = new List<Invoice>();
        internal readonly List<MiscellaneousPurchaseDocument> MiscellaneousPurchases = new List<MiscellaneousPurchaseDocument>();
        internal readonly Dictionary<string, ProductVolume> Volumes = new Dictionary<string, ProductVolume>(StringComparer.Ordinal);
        internal readonly List<OperationalProductLine> ProductLines = new List<OperationalProductLine>();
    }

    internal static class OperationalLedger
    {
        internal static OperationalSnapshot Read(bool includeDrafts = true, bool includeVolumes = false)
        {
            var snapshot = new OperationalSnapshot();
            var invoices = new Dictionary<string, Invoice>(StringComparer.Ordinal);
            MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: opening database transaction");
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: reading invoice headers");
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Uid,InvoiceNumber,IssueDate,CustomerCode,CustomerName," +
                        "COALESCE(DiscountAmountExact,CAST(DiscountAmount AS TEXT)),COALESCE(ExtraCostExact,CAST(ExtraCost AS TEXT))," +
                        "Status,OptionsJson,ManualNetAmountExact,InvoiceAmountSnapshotExact FROM Invoices" +
                        (includeDrafts ? "" : " WHERE Status<>'پیش‌نویس'");
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string uid = reader.GetString(0);
                            invoices.Add(uid, new Invoice
                            {
                                Uid = uid,
                                InvoiceNumber = reader.GetString(1),
                                IssueDate = DateTime.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                                CustomerCode = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                CustomerName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                DiscountAmount = Decimal(reader.GetValue(5)),
                                ExtraCost = Decimal(reader.GetValue(6)),
                                Status = reader.GetString(7),
                                Options = InvoiceOptions.FromJson(reader.IsDBNull(8) ? null : reader.GetString(8)),
                                ManualNetAmount = reader.IsDBNull(9) ? (decimal?)null : Decimal(reader.GetValue(9)),
                                InvoiceAmountSnapshot = reader.IsDBNull(10) ? (decimal?)null : Decimal(reader.GetValue(10))
                            });
                        }
                    }
                }
                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: invoice headers loaded (" + invoices.Count + "); reading invoice lines");

                var amounts = new Dictionary<string, decimal>(StringComparer.Ordinal);
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT InvoiceUid,COALESCE(AmountExact,CAST(Amount AS TEXT))" +
                        (includeVolumes
                            ? ",COALESCE(GrossWeightExact,CAST(GrossWeight AS TEXT)),COALESCE(BillableNetWeightExact,CAST(BillableNetWeight AS TEXT)),BasketCount,ProductName,BasketName,CargoNameSnapshot,GradeSnapshot,COALESCE(PriceExact,CAST(Price AS TEXT)),COALESCE(TarePerBasketExact,CAST(TarePerBasket AS TEXT)),COALESCE(LossPercentExact,CAST(LossPercent AS TEXT)),COALESCE(NetWeightExact,CAST(NetWeight AS TEXT)),AbsoluteLossExact,WeighbridgeRecordId"
                            : "") + " FROM InvoiceLines";
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string uid = reader.GetString(0);
                            if (!invoices.ContainsKey(uid)) continue;
                            decimal lineAmount = Decimal(reader.GetValue(1));
                            amounts.TryGetValue(uid, out decimal invoiceAmount);
                            amounts[uid] = invoiceAmount + lineAmount;
                            if (!includeVolumes) continue;

                            string productName = reader.IsDBNull(5) ? "" : reader.GetString(5);
                            string packagingName = reader.IsDBNull(6) ? "" : reader.GetString(6);
                            decimal grossWeight = Decimal(reader.GetValue(2));
                            decimal netWeight = Decimal(reader.GetValue(3));
                            int basketCount = reader.IsDBNull(4) ? 0 : Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture);
                            decimal tarePerBasket = Decimal(reader.GetValue(10));
                            decimal lossPercent = Decimal(reader.GetValue(11));
                            decimal rawNetWeight = Decimal(reader.GetValue(12));
                            decimal weightBeforeLoss = Math.Max(0m, grossWeight - tarePerBasket * basketCount);
                            decimal lossWeight = reader.IsDBNull(13)
                                ? weightBeforeLoss * lossPercent / 100m
                                : Decimal(reader.GetValue(13));
                            snapshot.ProductLines.Add(new OperationalProductLine
                            {
                                InvoiceUid = uid,
                                WeighbridgeRecordId = reader.IsDBNull(14) ? "" : reader.GetString(14),
                                ProductName = productName,
                                PackagingName = packagingName,
                                ProductTypeName = reader.IsDBNull(7) ? "" : reader.GetString(7),
                                GradeSnapshot = reader.IsDBNull(8) ? "" : reader.GetString(8),
                                BasketCount = basketCount,
                                GrossWeightKg = grossWeight,
                                BasketTareTotalKg = tarePerBasket * basketCount,
                                WeightBeforeLossKg = weightBeforeLoss,
                                LossWeightKg = lossWeight,
                                LossPercent = lossPercent,
                                RawNetWeightKg = rawNetWeight,
                                NetWeightKg = netWeight,
                                UnitPrice = Decimal(reader.GetValue(9)),
                                Amount = lineAmount
                            });

                            string key = OperationalVolumeKey.Create(uid, productName, packagingName);
                            if (!snapshot.Volumes.TryGetValue(key, out ProductVolume volume))
                            {
                                volume = new ProductVolume { InvoiceUid = uid, ProductName = productName, BasketName = packagingName };
                                snapshot.Volumes.Add(key, volume);
                            }
                            volume.Gross += grossWeight;
                            volume.WeightBeforeLoss += weightBeforeLoss;
                            volume.Net += netWeight;
                            volume.Loss += lossWeight;
                            volume.Baskets = checked(volume.Baskets + basketCount);
                        }
                    }
                }
                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: invoice lines loaded (" + snapshot.ProductLines.Count + " product rows); calculating totals");

                foreach (var amount in amounts)
                {
                    var aggregate = new InvoiceLine();
                    aggregate.RestoreCalculatedValues(0, 0, amount.Value);
                    invoices[amount.Key].Lines.Add(aggregate);
                }

                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: reading payments");
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT InvoiceUid,Method,COALESCE(AmountExact,CAST(Amount AS TEXT)),PaymentDate,DueDate,ChequeNumber,TrackingCode,Notes,ConfirmationState,EvidenceKey FROM Payments ORDER BY Id";
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            if (!invoices.TryGetValue(reader.GetString(0), out Invoice invoice)) continue;
                            invoice.Payments.Add(new Payment
                            {
                                Method = reader.IsDBNull(1) ? "" : reader.GetString(1),
                                Amount = Decimal(reader.GetValue(2)),
                                PaymentDate = reader.IsDBNull(3) ? (DateTime?)null : DateTime.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                                DueDate = reader.IsDBNull(4) ? (DateTime?)null : DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
                                ChequeNumber = reader.IsDBNull(5) ? "" : reader.GetString(5),
                                TrackingCode = reader.IsDBNull(6) ? "" : reader.GetString(6),
                                Notes = reader.IsDBNull(7) ? "" : reader.GetString(7),
                                ConfirmationState = reader.IsDBNull(8) || string.IsNullOrWhiteSpace(reader.GetString(8))
                                    ? "legacy" : reader.GetString(8),
                                EvidenceKey = reader.IsDBNull(9) ? "" : reader.GetString(9)
                            });
                        }
                    }
                }

                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: payments loaded; reading bank allocations");
                foreach (BankTransactionAllocation allocation in BankTransactionLedgerService.LoadAllActiveAllocations(connection, transaction))
                    if (invoices.TryGetValue(allocation.InvoiceUid, out Invoice invoice))
                        invoice.BankTransactionAllocations.Add(allocation);

                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: bank allocations loaded; reading miscellaneous purchases");
                snapshot.MiscellaneousPurchases.AddRange(MiscellaneousPurchaseService.ReadAll(connection, transaction, includeDrafts));
                MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: miscellaneous purchases loaded; committing snapshot");
                transaction.Commit();
            }

            snapshot.Invoices.AddRange(invoices.Values);
            MazandashtInvoiceStudio.App.SetSmokeProgress("Operational ledger: snapshot ready (" + snapshot.Invoices.Count + " invoices, " + snapshot.ProductLines.Count + " product rows)");
            return snapshot;
        }

        private static decimal Decimal(object value) => value == DBNull.Value
            ? 0m
            : decimal.Parse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
