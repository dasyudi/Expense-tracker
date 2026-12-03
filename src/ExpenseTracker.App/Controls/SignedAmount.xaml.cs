using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ExpenseTracker.App.Controls;

public sealed partial class SignedAmount : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SignedAmount), new PropertyMetadata("¥0"));

    public static readonly DependencyProperty IsIncomeProperty = DependencyProperty.Register(
        nameof(IsIncome), typeof(bool), typeof(SignedAmount), new PropertyMetadata(true, OnKindChanged));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsIncome
    {
        get => (bool)GetValue(IsIncomeProperty);
        set => SetValue(IsIncomeProperty, value);
    }

    public SignedAmount()
    {
        InitializeComponent();
        UpdateStyle();
    }

    private static void OnKindChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        => ((SignedAmount)sender).UpdateStyle();

    private void UpdateStyle()
        => Style = (Style)Application.Current.Resources[IsIncome ? "IncomeAmountStyle" : "ExpenseAmountStyle"];

    public double SymbolSize(double fontSize) => fontSize * 0.6;
    public double StrokeSize(double fontSize) => Math.Max(1, fontSize / 12);
    public string SignedText(bool isIncome, string text) => $"{(isIncome ? "+" : "−")} {text}";
}
