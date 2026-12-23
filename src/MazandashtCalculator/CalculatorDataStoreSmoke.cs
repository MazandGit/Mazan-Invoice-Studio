using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace MazandashtCalculator
{
    internal static class CalculatorDataStoreSmoke
    {
        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MindMazan-Calculator-Store-Smoke-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new CalculatorDataStore(directory);
                const string userA = "smoke-user-a";
                var viewModel = new CalculatorViewModel(store, userA);
                Assert(viewModel.Mode == CalculatorMode.Standard, "A new calculator session did not start in Standard mode.");
                const string userB = "smoke-user-b";
                viewModel.SetSessionVariable("temporary", 3m);
                viewModel.SetSessionVariable("price", 10.25m);
                Assert(viewModel.Variables.Any(variable => variable.Name == "temporary" && variable.DisplayName.Contains("نشست جاری")) &&
                    viewModel.Variables.Single(variable => variable.Name == "price").DisplayName.Contains("10.25") &&
                    !viewModel.Variables.Single(variable => variable.Name == "price").DisplayName.Any(character => character >= '۰' && character <= '۹'),
                    "Session-only variables were not available or their displayed numeric values were localized.");
                var nextSession = new CalculatorViewModel(store, userA);
                nextSession.LoadVariables();
                Assert(nextSession.Variables.All(variable => variable.Name != "temporary" && variable.Name != "price"),
                    "A session-only variable leaked into a later calculator session.");
                var resultViewModel = new CalculatorViewModel(new CalculatorDataStore(Path.Combine(directory, "result-invalidation")), userA);
                resultViewModel.SetSessionVariable("x", 3m);
                resultViewModel.SetExpression("x*2");
                Assert(resultViewModel.Calculate() && resultViewModel.HasValidResult && resultViewModel.Answer == "6" && resultViewModel.DisplayAnswer == "6",
                    "The calculator did not commit and display a valid variable-based result using English digits.");
                resultViewModel.SetSessionVariable("x", 4m);
                Assert(!resultViewModel.HasValidResult && resultViewModel.Answer == "8",
                    "Changing a session variable left a stale result marked as committed.");
                resultViewModel.SetExpression("۱۲۳۴.۵+1.5");
                Assert(resultViewModel.Calculate() && resultViewModel.Answer == "1236" && resultViewModel.DisplayAnswer == "1236",
                    "A localized input formula did not display its numeric result with English digits.");
                var otherUserSession = new CalculatorViewModel(store, userB);
                otherUserSession.SetSessionVariable("price", 99m);
                Assert(viewModel.Variables.Single(variable => variable.Name == "price").Value == 10.25m &&
                    otherUserSession.Variables.Single(variable => variable.Name == "price").Value == 99m,
                    "Session variables leaked between calculator instances or user sessions.");

                var result = new CalculatorExpressionEngine().Calculate("1+2", CalculatorMode.Standard);
                store.SaveHistory(userA, "1+2", CalculatorMode.Standard, result, null, "جمع یک و دو");
                store.SaveHistory(userB, "9+9", CalculatorMode.Standard,
                    new CalculatorExpressionEngine().Calculate("9+9", CalculatorMode.Standard), null);
                CalculatorHistoryItem userAHistory = store.ListHistory(userA).Single();
                Assert(store.ListHistory(userA).Count == 1 && store.ListHistory(userA, "1+").Count == 1 &&
                    userAHistory.DisplayExpressionText == "جمع یک و دو" && userAHistory.DisplayResultText == "3" &&
                    !userAHistory.CreatedAtLabel.Any(character => character >= '۰' && character <= '۹') &&
                    !userAHistory.StepsText.Any(character => character >= '۰' && character <= '۹'),
                    "Per-user history, display labels, search or English numeric rendering failed.");
                Assert(store.ListHistory(userB).Count == 1 && store.ListHistory(userB, "1+").Count == 0,
                    "History records leaked between calculator users.");

                store.SaveFormula(userA, "جمع مقدارها", "آزمون", "price+qty", new[] { "price", "qty" });
                SavedFormula formula = store.ListFormulas(userA, "جمع").Single();
                Assert(formula.Parameters.SequenceEqual(new[] { "price", "qty" }), "Saved formula parameters were not persisted.");
                Assert(store.ListFormulas(userB).Count == 0, "Saved formulas leaked between users.");
                store.SaveFormula(userA, formula.Name, "آزمون ویرایش", "price+qty+tax", new[] { "price", "qty", "tax" }, formula.Id);
                SavedFormula edited = store.ListFormulas(userA).Single();
                Assert(edited.Id == formula.Id && edited.Expression == "price+qty+tax" &&
                    edited.Parameters.SequenceEqual(new[] { "price", "qty", "tax" }), "Editing a saved formula replaced its identity or failed to update parameters.");
                bool duplicateNameRefused = false;
                try { store.SaveFormula(userA, "جمع مقدارها", "دیگر", "price", new[] { "price" }); }
                catch (InvalidOperationException) { duplicateNameRefused = true; }
                Assert(duplicateNameRefused && store.ListFormulas(userA).Count == 1,
                    "A duplicate formula name was accepted or damaged the existing formula.");
                bool crossUserEditRefused = false;
                try { store.SaveFormula(userB, "فرمول غیرمجاز", "آزمون", "price", new[] { "price" }, formula.Id); }
                catch (InvalidOperationException) { crossUserEditRefused = true; }
                Assert(crossUserEditRefused && store.ListFormulas(userB).Count == 0,
                    "A formula ID from another user was overwritten.");
                store.ToggleFavorite(userA, formula.Id);
                Assert(store.ListFormulas(userA).Single().IsFavorite, "Formula bookmark did not persist.");

                store.SetPreference(userA, "SmokeRestore", "before");
                string backup = store.CreateBackup();
                store.SetPreference(userA, "SmokeRestore", "after");
                store.DeleteHistory(userA, store.ListHistory(userA).Single().Id);
                bool refusedUnconfirmedRestore = false;
                try { store.RestoreBackup(backup, false); }
                catch (InvalidOperationException) { refusedUnconfirmedRestore = true; }
                Assert(refusedUnconfirmedRestore && store.GetPreference(userA, "SmokeRestore") == "after",
                    "A restore attempt without explicit confirmation modified data.");
                store.RestoreBackup(backup, true);
                Assert(store.GetPreference(userA, "SmokeRestore") == "before" && store.ListHistory(userA).Count == 1 &&
                    store.ListFormulas(userA).Single().IsFavorite,
                    "Confirmed SQLite restore did not recover user preferences, history and the saved formula.");
                Assert(store.ListHistory(userB).Count == 1,
                    "Restoring the sidecar damaged another user's separately scoped history.");
                var restoredSession = new CalculatorViewModel(store, userA);
                restoredSession.LoadVariables();
                Assert(restoredSession.Variables.Count == 0,
                    "Session-only variables unexpectedly appeared after creating a new calculator instance.");
                Assert(!File.Exists(Path.Combine(directory, "invoices.db")) &&
                    string.Equals(Path.GetFileName(store.DatabasePath), "CalculatorData.db", StringComparison.OrdinalIgnoreCase),
                    "Calculator persistence wrote to the invoice database instead of its isolated SQLite store.");
                Assert(!HasTable(store.DatabasePath, "CalculatorVariable"),
                    "Session-only variable values were stored in the calculator SQLite sidecar.");
            }
            finally
            {
                try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
                catch { }
            }
        }

        private static bool HasTable(string path, string tableName)
        {
            using (var connection = new SQLiteConnection("Data Source=" + path + ";Version=3;Pooling=False;Read Only=True;"))
            using (var command = connection.CreateCommand())
            {
                connection.Open();
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name";
                command.Parameters.AddWithValue("@name", tableName);
                return Convert.ToInt32(command.ExecuteScalar()) == 1;
            }
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
