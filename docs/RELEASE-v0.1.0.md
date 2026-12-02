Expense tracker 的首个 Windows x64 版本，使用 WinUI 3 官方原生控件。

- 个人收入、支出、自定义分类、日期与备注。
- 仅支持整数日元；支持月份筛选、备注搜索、收支和分类统计。
- SQLite 本地保存，无需登录；支持完整备份、校验恢复和 CSV 导出。

下载 `Expense-tracker-0.1.0-win-x64.zip`，完整解压后运行 `ExpenseTracker.exe`，请保留同目录的依赖文件。

运行要求：Windows 10 2004 或更高版本 / Windows 11 x64，已安装 [.NET 10 x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) 及 [Windows App Runtime 2.7.0 x64](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)。此版本依赖已安装的运行时，不含运行环境安装程序。

账本保存在 `%LOCALAPPDATA%\ExpenseTracker\ledger.db`。CSV 用于导出，本版本不支持 CSV 导入。

验证：Release 构建通过；19 项核心测试通过；已从发布目录实际启动，验证日元金额校验、收入、支出、自定义分类、编辑、筛选、统计、重启持久化及删除。
