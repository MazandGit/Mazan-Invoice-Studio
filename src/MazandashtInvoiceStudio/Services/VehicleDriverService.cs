using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class VehicleDriverRecord
    {
        internal string VehiclePlate;
        internal string DriverName;
        internal string DriverPhone;
    }

    internal static class VehicleDriverService
    {
        internal static VehicleDriverRecord Find(string plate)
        {
            string normalized = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(plate);
            if (normalized.Length == 0) return null;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT VehiclePlate,DriverName,DriverPhone FROM VehicleDrivers WHERE VehiclePlate=@plate";
                command.Parameters.AddWithValue("@plate", normalized);
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                        return new VehicleDriverRecord
                        {
                            VehiclePlate = reader.GetString(0),
                            DriverName = reader.IsDBNull(1) ? "" : reader.GetString(1),
                            DriverPhone = reader.IsDBNull(2) ? "" : reader.GetString(2)
                        };
            }
            return null;
        }

        internal static void Save(string plate, string driverName, string driverPhone)
        {
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            {
                Save(connection, transaction, plate, driverName, driverPhone);
                transaction.Commit();
            }
        }

        internal static void Save(SQLiteConnection connection, SQLiteTransaction transaction,
            string plate, string driverName, string driverPhone)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            string normalizedPlate = WeighbridgeColumnCatalog.NormalizeIranianVehiclePlate(plate);
            if (normalizedPlate.Length == 0) return;

            driverName = (driverName ?? "").Trim();
            if (driverName.Length > 200 || driverName.Any(char.IsControl))
                throw new ArgumentException("نام راننده حداکثر ۲۰۰ نویسه و بدون نویسهٔ کنترلی باشد.");
            driverPhone = (driverPhone ?? "").Trim();
            if (driverPhone.Length > 0) driverPhone = AccountService.Mobile(driverPhone);
            if (driverName.Length == 0 && driverPhone.Length == 0) return;

            string currentName = "", currentPhone = "";
            using (var lookup = connection.CreateCommand())
            {
                lookup.Transaction = transaction;
                lookup.CommandText = "SELECT DriverName,DriverPhone FROM VehicleDrivers WHERE VehiclePlate=@plate";
                lookup.Parameters.AddWithValue("@plate", normalizedPlate);
                using (var reader = lookup.ExecuteReader())
                    if (reader.Read())
                    {
                        currentName = reader.IsDBNull(0) ? "" : reader.GetString(0);
                        currentPhone = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    }
            }
            if (driverName.Length == 0) driverName = currentName;
            if (driverPhone.Length == 0) driverPhone = currentPhone;

            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = "UPDATE VehicleDrivers SET DriverName=@name,DriverPhone=@phone,UpdatedAt=@updated WHERE VehiclePlate=@plate";
                update.Parameters.AddWithValue("@name", driverName);
                update.Parameters.AddWithValue("@phone", driverPhone);
                update.Parameters.AddWithValue("@updated", now);
                update.Parameters.AddWithValue("@plate", normalizedPlate);
                if (update.ExecuteNonQuery() == 0)
                {
                    using (var insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = "INSERT INTO VehicleDrivers(VehiclePlate,DriverName,DriverPhone,UpdatedAt) VALUES(@plate,@name,@phone,@updated)";
                        insert.Parameters.AddWithValue("@plate", normalizedPlate);
                        insert.Parameters.AddWithValue("@name", driverName);
                        insert.Parameters.AddWithValue("@phone", driverPhone);
                        insert.Parameters.AddWithValue("@updated", now);
                        insert.ExecuteNonQuery();
                    }
                }
            }

            string displayName = driverName.Length > 0 ? driverName : "رانندهٔ پلاک " + normalizedPlate;
            ContactDirectoryService.Upsert(connection, transaction, "driver", normalizedPlate, displayName,
                driverPhone, null, null, "پلاک خودرو: " + normalizedPlate, null, "راننده");
        }
    }
}
