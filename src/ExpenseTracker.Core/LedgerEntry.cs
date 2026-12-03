using System.Globalization;

namespace ExpenseTracker.Core;

public enum EntryKind { Expense, Income }

public sealed record LedgerEntry(long Id, DateOnly Date, EntryKind Kind, string Category, long AmountYen, string Note)
{
    public bool IsIncome => Kind == EntryKind.Income;
    public bool IsExpense => Kind == EntryKind.Expense;
    public string DateText => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string KindText => Kind == EntryKind.Income ? "收入" : "支出";
    public string AmountValueText => $"¥{AmountYen:N0}";
    public string AmountText => $"{(Kind == EntryKind.Income ? "+" : "−")} {AmountValueText}";
}

public static class Money
{
    public const long MaxYen = 999_999_999;

    public static long ParseYen(string text)
    {
        if (!long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || amount <= 0 || amount > MaxYen)
            throw new ArgumentException("金额须为 ¥1–¥999,999,999 的整数。");
        return amount;
    }
}
