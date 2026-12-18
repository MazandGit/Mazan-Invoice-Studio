using System;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class ReminderServiceSmoke
    {
        internal static void Run()
        {
            const string settingKey = "AppReminders.v1";
            string previous = Database.GetSetting(settingKey, "");
            try
            {
                Database.SetSetting(settingKey, "");
                DateTime due = DateTime.SpecifyKind(DateTime.Now.AddMinutes(10), DateTimeKind.Local);
                AppReminder created = ReminderService.Add("یادآور آزمایشی", due);
                AppReminder loaded = ReminderService.Load().SingleOrDefault(item => item.Id == created.Id);
                if (loaded == null || loaded.Title != created.Title || loaded.DueAtLocalTicks != due.Ticks || loaded.Completed || loaded.Notified ||
                    string.IsNullOrWhiteSpace(loaded.DueLabel))
                    throw new InvalidOperationException("A saved reminder did not survive serialization with its local date/time and state.");

                ReminderService.MarkNotified(new[] { created.Id });
                if (!ReminderService.Load().Single(item => item.Id == created.Id).Notified)
                    throw new InvalidOperationException("A reminder notification was not persisted.");
                ReminderService.MarkCompleted(created.Id);
                if (!ReminderService.Load().Single(item => item.Id == created.Id).Completed)
                    throw new InvalidOperationException("Reminder completion was not persisted.");
                ReminderService.Delete(created.Id);
                if (ReminderService.Load().Any(item => item.Id == created.Id))
                    throw new InvalidOperationException("A deleted reminder remained in storage.");

                bool rejectedPast = false;
                try { ReminderService.Add("یادآور گذشته", DateTime.Now.AddMinutes(-1)); }
                catch (ArgumentException) { rejectedPast = true; }
                if (!rejectedPast) throw new InvalidOperationException("A past reminder was accepted.");
            }
            finally { Database.SetSetting(settingKey, previous); }
        }
    }
}
