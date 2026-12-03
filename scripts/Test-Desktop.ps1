param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\src\ExpenseTracker.App\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\ExpenseTracker.exe')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class DesktopWindow {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr handle);
}
'@

$artifactDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\artifacts\desktop-test'))
New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null
$previousDataDirectory = $env:EXPENSE_TRACKER_DATA_DIRECTORY
$env:EXPENSE_TRACKER_DATA_DIRECTORY = Join-Path $artifactDirectory ([Guid]::NewGuid().ToString('N'))
$script:appProcess = $null
$script:rootElement = $null

function Wait-For([scriptblock]$Action, [string]$Description) {
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    do {
        $result = & $Action
        if ($result) { return $result }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Timed out: $Description"
}

function Find-Control([string]$Name, [System.Windows.Automation.ControlType]$Type = $null) {
    $nameCondition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    $condition = $nameCondition
    if ($null -ne $Type) {
        $typeCondition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $Type)
        $condition = [System.Windows.Automation.AndCondition]::new($nameCondition, $typeCondition)
    }
    $elements = $script:rootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    foreach ($element in $elements) {
        if ($element.Current.IsEnabled -and -not $element.Current.IsOffscreen) { return $element }
    }
    return $null
}

function Get-Control([string]$Name, [System.Windows.Automation.ControlType]$Type = $null) {
    Wait-For { Find-Control $Name $Type } $Name
}

function Activate-Control($Element) {
    $pattern = $null
    if ($Element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) { $pattern.Invoke(); return }
    if ($Element.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) { $pattern.Select(); return }
    throw "No supported activation pattern: $($Element.Current.Name)"
}

function Set-Text([string]$Name, [string]$Value) {
    $element = Get-Control $Name ([System.Windows.Automation.ControlType]::Edit)
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($Value)
}

function Start-App {
    $script:appProcess = Start-Process -FilePath $Executable -PassThru
    Wait-For {
        $script:appProcess.Refresh()
        if ($script:appProcess.HasExited) { throw "App exited: $($script:appProcess.ExitCode)" }
        $script:appProcess.MainWindowHandle -ne [IntPtr]::Zero
    } 'main window' | Out-Null
    $script:rootElement = [System.Windows.Automation.AutomationElement]::FromHandle($script:appProcess.MainWindowHandle)
    [DesktopWindow]::SetForegroundWindow($script:appProcess.MainWindowHandle) | Out-Null
    Get-Control '记一笔' ([System.Windows.Automation.ControlType]::Button) | Out-Null
}

function Close-App {
    if ($script:appProcess -and -not $script:appProcess.HasExited) {
        $script:appProcess.CloseMainWindow() | Out-Null
        if (-not $script:appProcess.WaitForExit(5000)) { throw 'App did not close normally.' }
    }
}

function Save-Screenshot([string]$Name) {
    [DesktopWindow]::SetForegroundWindow($script:appProcess.MainWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 400
    $rectangle = $script:rootElement.Current.BoundingRectangle
    $bitmap = [Drawing.Bitmap]::new([int]$rectangle.Width, [int]$rectangle.Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen([int]$rectangle.X, [int]$rectangle.Y, 0, 0, $bitmap.Size)
        $bitmap.Save((Join-Path $artifactDirectory "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}

function Select-Entry([string]$Note = '桌面验证午餐') {
    Wait-For {
        $text = Find-Control $Note ([System.Windows.Automation.ControlType]::Text)
        if (-not $text) { return $false }
        $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
        $item = $text
        while ($item -and $item.Current.ControlType -ne [System.Windows.Automation.ControlType]::ListItem) { $item = $walker.GetParent($item) }
        if (-not $item) { return $false }
        Activate-Control $item
        $null -ne (Find-Control '删除' ([System.Windows.Automation.ControlType]::Button))
    } "select entry: $Note" | Out-Null
}

function Test-WindowChrome {
    $windowPattern = $script:rootElement.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Maximized)
    Wait-For { $windowPattern.Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Maximized } 'maximize' | Out-Null
    Save-Screenshot '06-maximized'
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Minimized)
    Wait-For { $windowPattern.Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Minimized } 'minimize' | Out-Null
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Normal)
    Wait-For { $windowPattern.Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Normal } 'restore' | Out-Null
    [DesktopWindow]::SetForegroundWindow($script:appProcess.MainWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 400
    $bounds = $script:rootElement.Current.BoundingRectangle
    $scale = [DesktopWindow]::GetDpiForWindow($script:appProcess.MainWindowHandle) / 96.0
    $hitY = [int]($bounds.Y + 24 * $scale)
    $hitX = [int]($bounds.X + $bounds.Width / 2)
    $coordinates = [IntPtr](($hitY -shl 16) -bor ($hitX -band 0xffff))
    $hit = [DesktopWindow]::SendMessage($script:appProcess.MainWindowHandle, 0x0084, [IntPtr]::Zero, $coordinates).ToInt32()
    if ($hit -ne 2) { throw "Title bar is not draggable. Hit-test returned $hit." }
}

try {
    Start-App
    Test-WindowChrome
    Save-Screenshot '01-empty'
    Activate-Control (Get-Control '记一笔' ([System.Windows.Automation.ControlType]::Button))
    Set-Text '金额（日元）' '1200.5'
    Set-Text '备注' '桌面验证午餐'
    Activate-Control (Get-Control '保存' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '金额须为 ¥1–¥999,999,999 的整数。' | Out-Null
    Set-Text '金额（日元）' '1200'
    Save-Screenshot '02-editor'
    Activate-Control (Get-Control '保存' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '桌面验证午餐' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Select-Entry
    Activate-Control (Get-Control '编辑' ([System.Windows.Automation.ControlType]::Button))
    Set-Text '金额（日元）' '1500'
    Activate-Control (Get-Control '保存' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '− ¥1,500' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Activate-Control (Get-Control '记一笔' ([System.Windows.Automation.ControlType]::Button))
    $kind = Get-Control '收支类型' ([System.Windows.Automation.ControlType]::ComboBox)
    $kind.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Activate-Control (Get-Control '收入' ([System.Windows.Automation.ControlType]::ListItem))
    Set-Text '金额（日元）' '300000'
    $category = Get-Control '分类' ([System.Windows.Automation.ControlType]::ComboBox)
    $editCondition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    $categoryEditor = $category.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editCondition)
    $categoryEditor.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('固定收入')
    Set-Text '备注' '桌面验证工资'
    Activate-Control (Get-Control '保存' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '+ ¥300,000' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Get-Control '固定收入' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Save-Screenshot '03-ledger'
    Set-Text '搜索账单备注' '没有这条账单'
    Get-Control '暂无账单' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Set-Text '搜索账单备注' ''
    Activate-Control (Get-Control '收支统计')
    Get-Control '− ¥1,500' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Save-Screenshot '04-statistics'
    Activate-Control (Get-Control '数据与备份')
    Get-Control '创建备份' ([System.Windows.Automation.ControlType]::Button) | Out-Null
    Save-Screenshot '05-data'
    Close-App
    Start-App
    Get-Control '桌面验证午餐' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Select-Entry
    Activate-Control (Get-Control '删除' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '删除账单' | Out-Null
    Activate-Control (Get-Control '删除' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '桌面验证工资' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Select-Entry '桌面验证工资'
    Activate-Control (Get-Control '删除' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '删除账单' | Out-Null
    Activate-Control (Get-Control '删除' ([System.Windows.Automation.ControlType]::Button))
    Get-Control '暂无账单' ([System.Windows.Automation.ControlType]::Text) | Out-Null
    Write-Output 'PASS: integrated title bar drag region, maximize/minimize/restore, launch, JPY validation, expense/income creation, custom category, edit, filter, statistics, backup page, restart persistence, delete.'
    Write-Output "Screenshots: $artifactDirectory"
} catch {
    if ($script:rootElement) {
        $script:rootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
            ForEach-Object { "$($_.Current.ControlType.ProgrammaticName): $($_.Current.Name)" } |
            Out-File -LiteralPath (Join-Path $artifactDirectory 'failure-tree.txt') -Encoding utf8
        Save-Screenshot 'failure'
    }
    throw
} finally {
    Close-App
    $env:EXPENSE_TRACKER_DATA_DIRECTORY = $previousDataDirectory
}
