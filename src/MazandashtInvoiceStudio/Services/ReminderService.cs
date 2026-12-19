using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using MazandashtInvoiceStudio.Core;

namespace MazandashtInvoiceStudio.Services
{
    [DataContract]
    internal sealed class AppReminder
    {
        [DataMember(Order = 1)] public string Id { get; set; } = "";
        [DataMember(Order = 2)] public string Title { get; set; } = "";
        [DataMember(Order = 3)] public long DueAtLocalTicks { get; set; }
        [DataMember(Order = 4)] public bool Completed { get; set; }
        [DataMember(Order = 5)] public bool Notified { get; set; }

        public DateTime DueAtLocal => new DateTime(DueAtLocalTicks, DateTimeKind.Local);
        public string DueLabel => PersianText.Digits(JalaliDate.Format(DueAtLocal) + " · " + DueAtLocal.ToString("HH:mm", CultureInfo.InvariantCulture));
        public string StateLabel => Completed ? "انجام‌شده" : DueAtLocal <= DateTime.Now ? (Notified ? "اعلان‌شده" : "سررسیدشده") : "در انتظار";
    }

    internal static class ReminderService
    {
        private const string SettingKey = "AppReminders.v1";

        internal static List<AppReminder> Load()
        {
            string json = Database.GetSetting(SettingKey, "");
            if (string.IsNullOrWhiteSpace(json)) return new List<AppReminder>();
            try
            {
                using (var input = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    return (List<AppReminder>)new DataContractJsonSerializer(typeof(List<AppReminder>)).ReadObject(input)
                        ?? new List<AppReminder>();
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("فهرست یادآورها قابل‌خواندن نیست؛ دادهٔ ذخیره‌شده دست‌نخورده باقی مانده است.", ex);
            }
        }

        internal static void Save(IList<AppReminder> reminders)
        {
            if (reminders == null) throw new ArgumentNullException(nameof(reminders));
            if (reminders.Count > 2000) throw new InvalidOperationException("حداکثر ۲۰۰۰ یادآور قابل نگهداری است.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (AppReminder reminder in reminders)
            {
                if (reminder == null || string.IsNullOrWhiteSpace(reminder.Id) || !ids.Add(reminder.Id) ||
                    string.IsNullOrWhiteSpace(reminder.Title) || reminder.Title.Length > 120 ||
                    reminder.DueAtLocalTicks < DateTime.MinValue.Ticks || reminder.DueAtLocalTicks > DateTime.MaxValue.Ticks)
                    throw new InvalidDataException("یکی از یادآورها معتبر نیست؛ تغییری ذخیره نشد.");
            }

            using (var output = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(List<AppReminder>)).WriteObject(output, reminders.ToList());
                Database.SetSetting(SettingKey, Encoding.UTF8.GetString(output.ToArray()));
            }
        }

        internal static AppReminder Add(string title, DateTime dueAtLocal)
        {
            title = (title ?? "").Trim();
            if (title.Length == 0 || title.Length > 120)
                throw new ArgumentException("عنوان یادآور را تا ۱۲۰ نویسه وارد کنید.");
            dueAtLocal = DateTime.SpecifyKind(dueAtLocal, DateTimeKind.Local);
            if (dueAtLocal <= DateTime.Now)
                throw new ArgumentException("زمان یادآور باید در آینده باشد.");
            var reminder = new AppReminder
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = title,
                DueAtLocalTicks = dueAtLocal.Ticks,
                Completed = false,
                Notified = false
            };
            List<AppReminder> reminders = Load();
            reminders.Add(reminder);
            Save(reminders);
            return reminder;
        }

        internal static void MarkNotified(IEnumerable<string> ids)
        {
            var set = new HashSet<string>(ids ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            if (set.Count == 0) return;
            List<AppReminder> reminders = Load();
            bool changed = false;
            foreach (AppReminder reminder in reminders.Where(item => set.Contains(item.Id) && !item.Completed && !item.Notified))
            {
                reminder.Notified = true;
                changed = true;
            }
            if (changed) Save(reminders);
        }

        internal static void MarkCompleted(string id)
        {
            Update(id, reminder => reminder.Completed = true);
        }

        internal static void Delete(string id)
        {
            List<AppReminder> reminders = Load();
            if (reminders.RemoveAll(reminder => string.Equals(reminder.Id, id, StringComparison.Ordinal)) == 0)
                throw new InvalidOperationException("یادآور انتخاب‌شده دیگر وجود ندارد؛ فهرست را بازخوانی کنید.");
            Save(reminders);
        }

        private static void Update(string id, Action<AppReminder> update)
        {
            List<AppReminder> reminders = Load();
            AppReminder reminder = reminders.SingleOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
            if (reminder == null) throw new InvalidOperationException("یادآور انتخاب‌شده دیگر وجود ندارد؛ فهرست را بازخوانی کنید.");
            update(reminder);
            Save(reminders);
        }
    }
}
