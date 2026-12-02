# Expense tracker

使用 **C#、WinUI 3 和 SQLite** 编写的 Windows 个人离线账本。界面为中文，使用 Windows 官方原生控件，并跟随系统深浅色。

## 功能

- 收入和支出的新增、编辑、删除；支持日期、分类、自定义分类及备注。
- 按月份、分类和备注筛选；按当前筛选汇总收入、支出及结余。
- 收支统计页展示所选月份的全部账单和分类占比。
- 仅使用日元，金额为 **1 至 999,999,999 的整数**，无货币换算。
- SQLite 本地持久化，无需登录，应用不包含网络请求。
- 导出当前筛选结果为 UTF-8 BOM CSV，金额列为整数日元。
- 创建完整账本备份；恢复前校验文件，并自动备份现有账本。

## 下载和运行

从 [GitHub Releases](https://github.com/dasyudi/Expense-tracker/releases) 下载对应版本的 `Expense-tracker-版本-win-x64.zip`，**完整解压**后运行 `ExpenseTracker.exe`。请保留同目录的 DLL、JSON 等依赖文件。

当前发布为依赖运行时的 Windows x64 版本，运行环境为：

- Windows 10 版本 2004（19041）或更高版本，或 Windows 11。
- [.NET 10 Runtime x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。已安装 .NET 10 SDK 的电脑也可运行。
- [Windows App Runtime 2.7.0 x64](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads) 或同一主版本的兼容更新。

应用不会替你安装运行环境。如果无法启动，请先检查以上依赖。

## 数据和备份

默认数据文件位于 `%LOCALAPPDATA%\ExpenseTracker\ledger.db`，可在“数据与备份”页面打开所在文件夹。

备份是包含所有账单的 `.db` 文件。恢复会替换当前账本，恢复前的自动备份保存在数据目录的 `Backups` 子目录。CSV 用于查阅和分析，本版本不支持 CSV 导入。

账单和备份未加密，请保存到适合存放个人财务资料的位置。

## 开发

使用已安装的官方 .NET SDK **10.0.403**、Windows SDK **10.0.26100.0** 及 Visual Studio Build Tools 2026。WinUI 和 SQLite 的 NuGet 包保存在项目的 `.packages` 目录，不会修改 PATH 或下载额外的 SDK。`packages.lock.json` 固定传递依赖。

```powershell
dotnet build src/ExpenseTracker.App/ExpenseTracker.App.csproj -c Release -p:Platform=x64
dotnet test tests/ExpenseTracker.Core.Tests/ExpenseTracker.Core.Tests.csproj -c Release
```

Windows 桌面流程测试使用系统自带的 Windows PowerShell 5.1、UI Automation 和 System.Drawing：

```powershell
powershell.exe -NoProfile -File scripts/Test-Desktop.ps1
```

该测试会实际打开窗口，在 `artifacts/desktop-test` 的独立数据目录中验证整数日元校验、收入、支出、自定义分类、编辑、筛选、统计、重启持久化和删除，并保存界面截图。请在已登录且未锁定的 Windows 桌面执行。

可通过进程环境变量 `EXPENSE_TRACKER_DATA_DIRECTORY` 指定独立数据目录；未设置时使用默认位置。

发布目录：

```powershell
dotnet publish src/ExpenseTracker.App/ExpenseTracker.App.csproj -c Release -p:Platform=x64 --self-contained false -o artifacts/Expense-tracker-0.1.0-win-x64
```

## 目录

- `src/ExpenseTracker.App`：WinUI 窗口、记账对话框和文件选择器。
- `src/ExpenseTracker.Core`：金额校验、SQLite 账本、备份恢复、CSV 导出。
- `tests/ExpenseTracker.Core.Tests`：数据与金额测试。
- `scripts/Test-Desktop.ps1`：Windows 原生界面流程测试。
