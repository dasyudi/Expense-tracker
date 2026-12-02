using System.Globalization;

namespace ExpenseTracker.Core;

public enum EntryKind { Expense, Income }

public sealed record LedgerEntry(long Id, DateOnly Date, EntryKind Kind, string Category, long AmountYen, string Note)
{
    public string DateText => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string KindText => Kind == EntryKind.Income ? "收入" : "支出";
    public string AmountText => $"{(Kind == EntryKind.Income ? "+" : "−")} ¥{AmountYen:N0}";
}

public static class Money
{
    public const long MaxYen = 999_999_999;

    public static long ParseYen(string text)
    {
        if (!long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || amount <= 0 || amount > MaxYen)
            throw new ArgumentException("请输入整数日元金额，范围为 1 至 999,999,999，不含小数或千位分隔符。");
        return amount;
    }
}
