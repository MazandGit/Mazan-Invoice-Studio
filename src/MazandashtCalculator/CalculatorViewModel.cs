using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MazandashtCalculator
{
    /// <summary>WPF-independent calculation/session state used by the calculator view.</summary>
    internal sealed class CalculatorViewModel : INotifyPropertyChanged
    {
        private readonly CalculatorDataStore store;
        private readonly CalculatorExpressionEngine engine = new CalculatorExpressionEngine();
        private readonly string userId;
        private readonly Dictionary<string, decimal> sessionVariables = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        private string expression = "";
        private string answer = "0";
        private string status = "آمادهٔ محاسبه؛ برای توابع مثلثاتی ابتدا DEG یا RAD را انتخاب کنید.";
        private CalculatorMode mode = CalculatorMode.Standard;
        private CalculatorAngleUnit? angleUnit;
        private CalculationResult lastCalculation;
        private bool hasResult;
        private decimal lastAnswer;
        private bool hasPreviousAnswer;
        private decimal memory;
        private bool hasMemory;

        internal CalculatorViewModel(CalculatorDataStore store, string userId)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.userId = string.IsNullOrWhiteSpace(userId) ? throw new ArgumentException("شناسهٔ کاربر خالی است.", nameof(userId)) : userId;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public ObservableCollection<CalculationStep> Steps { get; } = new ObservableCollection<CalculationStep>();
        public ObservableCollection<CalculatorHistoryItem> History { get; } = new ObservableCollection<CalculatorHistoryItem>();
        public ObservableCollection<SavedFormula> Formulas { get; } = new ObservableCollection<SavedFormula>();
        public ObservableCollection<SessionVariable> Variables { get; } = new ObservableCollection<CalculatorVariable>();

        public string Expression { get => expression; private set { if (expression == value) return; expression = value; OnPropertyChanged(); } }
        public string Answer { get => answer; private set { if (answer == value) return; answer = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayAnswer)); } }
        public string DisplayAnswer => PersianDigits(answer);
        public string Status { get => status; private set { if (status == value) return; status = value; OnPropertyChanged(); } }
        public CalculatorMode Mode => mode;
        public CalculatorAngleUnit? AngleUnit => angleUnit;
        public bool HasMemory => hasMemory;
        public decimal MemoryValue => memory;
        public bool HasValidResult => hasResult;
        internal CalculationResult LastCalculation => lastCalculation;
        internal string UserId => userId;

        internal void SetExpression(string value)
        {
            string candidate = value ?? "";
            if (candidate.Length > CalculatorExpressionEngine.MaximumExpressionLength)
            {
                Status = "طول فرمول از سقف ۵۱۲ نویسه بیشتر است.";
                return;
            }
            Expression = candidate;
            InvalidateResult();
            Preview();
        }

        internal void SetMode(CalculatorMode newMode)
        {
            mode = newMode;
            OnPropertyChanged(nameof(Mode));
            InvalidateResult();
            Preview();
        }

        internal void SetAngleUnit(CalculatorAngleUnit? unit, bool persist = true)
        {
            angleUnit = unit;
            OnPropertyChanged(nameof(AngleUnit));
            if (persist && unit.HasValue) store.SetPreference(userId, "AngleUnit", unit.Value.ToString());
            InvalidateResult();
            Preview();
        }

        internal void RestoreAnglePreference()
        {
            string saved = store.GetPreference(userId, "AngleUnit", "");
            if (Enum.TryParse(saved, true, out CalculatorAngleUnit parsed)) SetAngleUnit(parsed, false);
        }

        internal bool Calculate(IDictionary<string, decimal> overrides = null, string expressionOverride = null)
        {
            string input = expressionOverride ?? Expression;
            if (string.IsNullOrWhiteSpace(input))
            {
                Status = "فرمولی برای محاسبه وارد نشده است.";
                return false;
            }
            CalculationResult result;
            try
            {
                result = engine.Calculate(input, mode, VariablesForCalculation(overrides), angleUnit);
            }
            catch (Exception calculationError)
            {
                lastCalculation = null;
                hasResult = false;
                Answer = "—";
                Steps.Clear();
                Status = calculationError.Message;
                try { store.SaveHistory(userId, input, mode, null, calculationError); }
                catch (Exception historyError) { Status += " (ثبت خطا در تاریخچه هم ناموفق بود: " + historyError.Message + ")"; }
                OnPropertyChanged(nameof(HasValidResult));
                return false;
            }

            lastCalculation = result;
            hasResult = true;
            lastAnswer = result.Value;
            hasPreviousAnswer = true;
            if (expressionOverride != null) Expression = input;
            Answer = CalculatorExpressionEngine.Format(result.Value);
            ReplaceSteps(result.Steps);
            Status = "محاسبه با موفقیت انجام شد؛ هر مرحله از همان درخت عبارت به‌دست آمده است.";
            try { store.SaveHistory(userId, input, mode, result, null); }
            catch (Exception historyError) { Status = "محاسبه انجام شد؛ ذخیرهٔ تاریخچه ممکن نشد: " + historyError.Message; }
            OnPropertyChanged(nameof(HasValidResult));
            return true;
        }

        internal void RecordExternalResult(string expression, string description, decimal value)
        {
            CalculationResult result = engine.Calculate(expression, mode, VariablesForCalculation(null), angleUnit);
            if (result.Value != value) throw new InvalidOperationException("نتیجهٔ تبدیل با محاسبهٔ قابل‌تکرار یکسان نیست؛ چیزی ثبت نشد.");
            lastCalculation = result;
            hasResult = true;
            lastAnswer = value;
            hasPreviousAnswer = true;
            Expression = expression;
            Answer = CalculatorExpressionEngine.Format(value);
            ReplaceSteps(result.Steps);
            Status = (description ?? expression) + "  →  " + Answer;
            try { store.SaveHistory(userId, expression, mode, result, null, description); }
            catch (Exception historyError) { Status += " (ذخیرهٔ تاریخچه ممکن نشد: " + historyError.Message + ")"; }
            OnPropertyChanged(nameof(HasValidResult));
        }

        internal void Clear()
        {
            SetExpression("");
            Answer = "0";
            Steps.Clear();
            Status = "فرمول پاک شد؛ حافظه و داده‌های ذخیره‌شده حفظ شدند.";
        }

        internal void LoadHistory(string search = null)
        {
            History.Clear();
            foreach (CalculatorHistoryItem item in store.ListHistory(userId, search)) History.Add(item);
        }

        internal void LoadFormulas(string search = null)
        {
            Formulas.Clear();
            foreach (SavedFormula formula in store.ListFormulas(userId, search)) Formulas.Add(formula);
        }

        internal void LoadVariables()
        {
            Variables.Clear();
            foreach (KeyValuePair<string, decimal> variable in sessionVariables.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
                Variables.Add(new SessionVariable { Name = variable.Key, Value = variable.Value });
        }

        internal void SetSessionVariable(string name, decimal value)
        {
            string cleanName = (name ?? "").Trim().TrimStart('@');
            if (!CalculatorExpressionEngine.IsValidVariableName(cleanName)) throw new InvalidOperationException("نام متغیر معتبر نیست.");
            sessionVariables[cleanName] = value;
            LoadVariables();
            InvalidateResult();
            Preview();
        }

        internal void DeleteVariable(string name)
        {
            string cleanName = (name ?? "").Trim().TrimStart('@');
            sessionVariables.Remove(cleanName);
            LoadVariables();
            InvalidateResult();
            Preview();
        }

        internal void SaveFormula(string name, string category, string formula, string formulaId = null)
        {
            IReadOnlyList<string> parameters = CalculatorExpressionEngine.FindVariables(formula);
            store.SaveFormula(userId, name, category, formula, parameters, formulaId);
            LoadFormulas();
        }

        internal void DeleteFormula(string formulaId)
        {
            store.DeleteFormula(userId, formulaId);
            LoadFormulas();
        }

        internal void ToggleFavorite(string formulaId)
        {
            store.ToggleFavorite(userId, formulaId);
            LoadFormulas();
        }

        internal void DeleteHistory(long historyId)
        {
            store.DeleteHistory(userId, historyId);
            LoadHistory();
        }

        internal void MemoryClear()
        {
            memory = 0m; hasMemory = false;
            OnPropertyChanged(nameof(HasMemory)); OnPropertyChanged(nameof(MemoryValue));
        }

        internal void MemoryAdd(bool subtract)
        {
            decimal current = 0m;
            decimal.TryParse(Answer, NumberStyles.Float, CultureInfo.InvariantCulture, out current);
            memory = subtract ? checked(memory - current) : checked(memory + current);
            hasMemory = true;
            OnPropertyChanged(nameof(HasMemory)); OnPropertyChanged(nameof(MemoryValue));
        }

        internal void MemoryRecall()
        {
            SetExpression(CalculatorExpressionEngine.Format(memory));
        }

        internal void SetStatus(string value) => Status = value ?? "";
        internal void SetPreference(string key, string value) => store.SetPreference(userId, key, value);
        internal string GetPreference(string key, string fallback = "") => store.GetPreference(userId, key, fallback);

        private void InvalidateResult()
        {
            lastCalculation = null;
            hasResult = false;
            OnPropertyChanged(nameof(HasValidResult));
        }

        private void Preview()
        {
            if (string.IsNullOrWhiteSpace(Expression))
            {
                if (!hasResult) Answer = "0";
                Steps.Clear();
                return;
            }
            try
            {
                CalculationResult preview = engine.Calculate(Expression, mode, VariablesForCalculation(null), angleUnit);
                Answer = CalculatorExpressionEngine.Format(preview.Value);
                ReplaceSteps(preview.Steps);
                Status = "پیش‌نمایش؛ برای ثبت در تاریخچه Enter یا = را بزنید.";
            }
            catch (Exception ex)
            {
                Answer = "—";
                Steps.Clear();
                Status = ex.Message;
            }
        }

        private IDictionary<string, decimal> VariablesForCalculation(IDictionary<string, decimal> overrides)
        {
            var values = new Dictionary<string, decimal>(sessionVariables, StringComparer.OrdinalIgnoreCase);
            if (hasPreviousAnswer) values["Ans"] = lastAnswer;
            if (overrides != null)
                foreach (KeyValuePair<string, decimal> pair in overrides) values[pair.Key] = pair.Value;
            return values;
        }

        private void ReplaceSteps(IEnumerable<CalculationStep> values)
        {
            Steps.Clear();
            foreach (CalculationStep step in values ?? Enumerable.Empty<CalculationStep>()) Steps.Add(step);
        }

        private static string PersianDigits(string value)
        {
            var builder = new System.Text.StringBuilder(value == null ? 0 : value.Length);
            foreach (char character in value ?? "")
                builder.Append(character >= '0' && character <= '9' ? (char)('۰' + character - '0') : character);
            return builder.ToString();
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
