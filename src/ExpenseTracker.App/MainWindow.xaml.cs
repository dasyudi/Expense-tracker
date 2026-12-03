using System.Globalization;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Data;
using ExpenseTracker.App.Controls;
using ExpenseTracker.Core;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace ExpenseTracker.App;

public sealed partial class MainWindow : Window
{
    private LedgerStore? store;
    private bool refreshing;
    private bool dialogOpen;
    private IReadOnlyList<LedgerEntry> visibleEntries = [];
    private static readonly string[] ExpenseCategories = ["餐饮", "购物", "交通", "居住", "生活缴费", "娱乐", "医疗", "学习", "旅行", "其他支出"];
    private static readonly string[] IncomeCategories = ["工资", "奖金", "兼职", "投资收益", "红包", "其他收入"];

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1160, 820));
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 760;
            presenter.PreferredMinimumHeight = 600;
        }
        MonthPicker.Date = DateTimeOffset.Now;
        ContentRoot.Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ContentRoot.Loaded -= OnLoaded;
        try
        {
            var dataDirectory = Environment.GetEnvironmentVariable("EXPENSE_TRACKER_DATA_DIRECTORY");
            if (string.IsNullOrWhiteSpace(dataDirectory))
                dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExpenseTracker");
            var dataPath = Path.Combine(dataDirectory, "ledger.db");
            store = new LedgerStore(dataPath);
            DataPathText.Text = dataPath;
            RefreshCategories();
            Refresh();
        }
        catch (Exception exception)
        {
            AddButton.IsEnabled = false;
            ShowError(exception);
        }
    }

    private DateOnly? SelectedMonth => AllMonths.IsChecked == true ? null : DateOnly.FromDateTime(MonthPicker.Date.DateTime);

    private void RefreshCategories()
    {
        if (store is null) return;
        refreshing = true;
        try
        {
            var selected = CategoryFilter.SelectedItem as string;
            var categories = new[] { "全部分类" }.Concat(ExpenseCategories).Concat(IncomeCategories)
                .Concat(store.Read().Select(x => x.Category)).Distinct().ToList();
            CategoryFilter.ItemsSource = categories;
            CategoryFilter.SelectedItem = selected is not null && categories.Contains(selected) ? selected : categories[0];
        }
        finally { refreshing = false; }
    }

    private void Refresh()
    {
        if (store is null || refreshing) return;
        try
        {
            MonthPicker.IsEnabled = AllMonths.IsChecked != true;
            var selectedCategory = CategoryFilter.SelectedItem as string;
            visibleEntries = store.Read(SelectedMonth, selectedCategory == "全部分类" ? null : selectedCategory, SearchBox.Text);
            EntryList.ItemsSource = visibleEntries;
            var income = visibleEntries.Where(x => x.Kind == EntryKind.Income).Sum(x => (decimal)x.AmountYen);
            var expense = visibleEntries.Where(x => x.Kind == EntryKind.Expense).Sum(x => (decimal)x.AmountYen);
            IncomeText.Text = $"¥{income:N0}";
            ExpenseText.Text = $"¥{expense:N0}";
            BalanceText.Text = $"¥{income - expense:N0}";
            EmptyState.Visibility = visibleEntries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EntryCount.Text = $"{visibleEntries.Count} 笔";
            RefreshStats();
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void RefreshStats()
    {
        if (store is null) return;
        var entries = store.Read(SelectedMonth);
        StatsPeriod.Text = SelectedMonth is { } month ? month.ToString("yyyy 年 MM 月", CultureInfo.InvariantCulture) : "全部月份";
        var income = entries.Where(x => x.Kind == EntryKind.Income).Sum(x => (decimal)x.AmountYen);
        var expense = entries.Where(x => x.Kind == EntryKind.Expense).Sum(x => (decimal)x.AmountYen);
        StatsIncome.Text = $"¥{income:N0}";
        StatsExpense.Text = $"¥{expense:N0}";
        StatsBalance.Text = $"结余 ¥{income - expense:N0}";
        FillGroups(ExpenseGroups, entries.Where(x => x.Kind == EntryKind.Expense), EntryKind.Expense);
        FillGroups(IncomeGroups, entries.Where(x => x.Kind == EntryKind.Income), EntryKind.Income);
    }

    private static void FillGroups(StackPanel panel, IEnumerable<LedgerEntry> entries, EntryKind kind)
    {
        panel.Children.Clear();
        var groups = entries.GroupBy(x => x.Category).Select(g => new { Category = g.Key, Yen = g.Sum(x => (decimal)x.AmountYen) }).OrderByDescending(g => g.Yen).ToList();
        var total = groups.Sum(g => g.Yen);
        if (total == 0) { panel.Children.Add(new TextBlock { Text = "暂无记录" }); return; }
        foreach (var group in groups)
        {
            var stack = new StackPanel { Spacing = 6 };
            var amount = new SignedAmount { Text = $"¥{group.Yen:N0}", IsIncome = kind == EntryKind.Income };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            var category = new TextBlock { Text = group.Category, TextLineBounds = TextLineBounds.Tight, VerticalAlignment = VerticalAlignment.Center };
            var share = new TextBlock { Text = $"({group.Yen / total:P1})", TextLineBounds = TextLineBounds.Tight, VerticalAlignment = VerticalAlignment.Center };
            foreach (var label in new[] { category, share }) label.SetBinding(TextBlock.ForegroundProperty, new Binding
            {
                Source = amount, Path = new PropertyPath(nameof(Control.Foreground))
            });
            row.Children.Add(category);
            row.Children.Add(amount);
            row.Children.Add(share);
            stack.Children.Add(row);
            var progress = new ProgressBar { Minimum = 0, Maximum = 100, Value = (double)(group.Yen / total * 100) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(progress, $"{group.Category}占比");
            stack.Children.Add(progress);
            panel.Children.Add(stack);
        }
    }

    private void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (LedgerPanel is null) return;
        var tag = (args.SelectedItem as NavigationViewItem)?.Tag?.ToString() ?? "ledger";
        LedgerPanel.Visibility = tag == "ledger" ? Visibility.Visible : Visibility.Collapsed;
        StatsPanel.Visibility = tag == "stats" ? Visibility.Visible : Visibility.Collapsed;
        DataPanel.Visibility = tag == "data" ? Visibility.Visible : Visibility.Collapsed;
        AddButton.Visibility = tag == "data" ? Visibility.Collapsed : Visibility.Visible;
        PageTitle.Text = tag switch { "stats" => "收支统计", "data" => "数据与备份", _ => "我的账单" };
    }

    private void TitleBar_PaneToggleRequested(TitleBar sender, object args) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void Filters_Changed(object sender, RoutedEventArgs e) => Refresh();
    private void Month_DateChanged(object sender, DatePickerValueChangedEventArgs e) => Refresh();
    private void Category_Changed(object sender, SelectionChangedEventArgs e) => Refresh();
    private void Search_Changed(object sender, TextChangedEventArgs e) => Refresh();
    private void Entry_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => EditButton.IsEnabled = DeleteButton.IsEnabled = EntryList.SelectedItem is LedgerEntry;
    private async void Add_Click(object sender, RoutedEventArgs e) => await EditEntry(null);
    private async void Edit_Click(object sender, RoutedEventArgs e) { if (EntryList.SelectedItem is LedgerEntry entry) await EditEntry(entry); }
    private async void Entry_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e) { if (EntryList.SelectedItem is LedgerEntry entry) await EditEntry(entry); }

    private async Task EditEntry(LedgerEntry? entry)
    {
        if (store is null || dialogOpen) return;
        dialogOpen = true;
        try
        {
            var type = new ComboBox { Header = "收支类型", ItemsSource = new[] { "支出", "收入" }, SelectedIndex = entry?.Kind == EntryKind.Income ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            var amount = new TextBox { Header = "金额（日元）", Text = entry is null ? "" : (entry.AmountYen).ToString("F0", CultureInfo.InvariantCulture), MaxLength = 16, InputScope = new InputScope { Names = { new InputScopeName { NameValue = InputScopeNameValue.Number } } } };
            var category = new ComboBox { Header = "分类", IsEditable = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            void UpdateCategories()
            {
                var kind = type.SelectedIndex == 1 ? EntryKind.Income : EntryKind.Expense;
                category.ItemsSource = (kind == EntryKind.Income ? IncomeCategories : ExpenseCategories)
                    .Concat(store.Read().Where(x => x.Kind == kind).Select(x => x.Category)).Distinct().ToArray();
                category.SelectedIndex = 0;
            }
            UpdateCategories();
            if (entry is not null) category.Text = entry.Category;
            type.SelectionChanged += (_, _) => UpdateCategories();
            var date = new CalendarDatePicker { Header = "日期", DateFormat = "{year.full}-{month.integer(2)}-{day.integer(2)}", Date = new DateTimeOffset((entry?.Date ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue)), HorizontalAlignment = HorizontalAlignment.Stretch };
            var note = new TextBox { Header = "备注", Text = entry?.Note ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 500, MaxHeight = 112 };
            var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false, IsOpen = false };
            var fields = new StackPanel { Spacing = 14, MinWidth = 320 };
            foreach (var field in new FrameworkElement[] { type, amount, category, date, note, error }) fields.Children.Add(field);
            var dialog = new ContentDialog { XamlRoot = ContentRoot.XamlRoot, Title = entry is null ? "记一笔" : "编辑账单", PrimaryButtonText = "保存", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Primary, Content = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            var saved = false;
            dialog.PrimaryButtonClick += (_, args) =>
            {
                try
                {
                    if (date.Date is null) throw new ArgumentException("日期无效。");
                    var categoryText = category.Text?.Trim() ?? "";
                    if (categoryText.Length == 0) categoryText = category.SelectedItem as string ?? "";
                    store.Save(new LedgerEntry(entry?.Id ?? 0, DateOnly.FromDateTime(date.Date.Value.DateTime), type.SelectedIndex == 1 ? EntryKind.Income : EntryKind.Expense, categoryText, Money.ParseYen(amount.Text), note.Text));
                    saved = true;
                }
                catch (Exception exception) { args.Cancel = true; error.Message = exception.Message; error.IsOpen = true; }
            };
            await dialog.ShowAsync();
            if (saved)
            {
                RefreshCategories(); Refresh();
            }
        }
        catch (Exception exception) { ShowError(exception); }
        finally { dialogOpen = false; }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (store is null || dialogOpen || EntryList.SelectedItem is not LedgerEntry entry) return;
        dialogOpen = true;
        try
        {
            var details = new StackPanel { Spacing = 12 };
            details.Children.Add(new TextBlock { Text = $"{entry.DateText} · {entry.Category}" });
            details.Children.Add(new SignedAmount { Text = entry.AmountValueText, IsIncome = entry.IsIncome });
            var dialog = new ContentDialog { XamlRoot = ContentRoot.XamlRoot, Title = "删除账单", Content = details, PrimaryButtonText = "删除", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary) { store.Delete(entry.Id); RefreshCategories(); Refresh(); }
        }
        catch (Exception exception) { ShowError(exception); }
        finally { dialogOpen = false; }
    }

    private FileSavePicker SavePicker(string extension, string name, string description)
    {
        var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = name };
        picker.FileTypeChoices.Add(description, new[] { extension });
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        return picker;
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (store is null) return;
        try
        {
            var snapshot = visibleEntries.ToList();
            var file = await SavePicker(".csv", $"Expense-tracker-{DateTime.Now:yyyyMMdd-HHmmss}", "CSV 账单").PickSaveFileAsync();
            if (file is null) return;
            LedgerStore.ExportCsv(snapshot, file.Path);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (store is null) return;
        try
        {
            var file = await SavePicker(".db", $"Expense-tracker-backup-{DateTime.Now:yyyyMMdd-HHmmss}", "账本备份").PickSaveFileAsync();
            if (file is null) return;
            store.Backup(file.Path);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (store is null || dialogOpen) return;
        dialogOpen = true;
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(".db");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;
            var dialog = new ContentDialog { XamlRoot = ContentRoot.XamlRoot, Title = "恢复账本", Content = file.Path, PrimaryButtonText = "恢复", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            store.Restore(file.Path);
            RefreshCategories(); Refresh();
        }
        catch (Exception exception) { ShowError(exception); }
        finally { dialogOpen = false; }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (store is null) return;
        try { Process.Start(new ProcessStartInfo { FileName = Path.GetDirectoryName(store.DatabasePath)!, UseShellExecute = true }); }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ShowError(Exception exception)
    {
        Notice.Title = "错误"; Notice.Message = exception.Message; Notice.Severity = InfoBarSeverity.Error; Notice.IsOpen = true;
    }
}
