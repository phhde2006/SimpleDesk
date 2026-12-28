[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$WorkRoot,
    [Parameter(Mandatory=$true)][string]$Executable
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or $PSVersionTable.PSVersion -lt [version]'5.1') {
    throw 'Run with Windows PowerShell 5.1 (powershell.exe).'
}

# Refuse a renamed release executable before starting any process.
function Assert-LoginBuild([string]$Path) {
    if ([IO.Path]::GetFileName($Path) -cne 'VerifyDesktop.exe' -or
        [Reflection.AssemblyName]::GetAssemblyName($Path).Name -cne 'VerifyDesktop' -or
        [Diagnostics.FileVersionInfo]::GetVersionInfo($Path).ProductName -cne '简桌 · SimpleDesk') {
        throw 'Only the dedicated VerifyDesktop.exe process-test build is permitted.'
    }
}
$source = (Get-Item -LiteralPath $Executable).FullName
Assert-LoginBuild $source
Add-Type -AssemblyName UIAutomationTypes,UIAutomationClient,WindowsBase
$root = Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ('Login-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Expected a fresh sandbox.' }
$a = Join-Path $root 'A\VerifyDesktop.exe'
$b = Join-Path $root 'B\VerifyDesktop.exe'
$account = Join-Path $root '模拟账户'
$desktop = Join-Path $account '模拟桌面'
$plan = Join-Path $account '本地数据\一键部署.bin'
$hidden = Join-Path $account '图标隐藏.txt'
$link = Join-Path $account '启动\简桌.lnk'
$shortcuts = Join-Path $desktop '快捷方式'
foreach ($file in @($a,$b)) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::Copy($source,$file)
    Assert-LoginBuild $file
}
foreach ($name in @('课程','研究 & 开发','文档','图片')) {
    [void][IO.Directory]::CreateDirectory((Join-Path $desktop $name))
}
$sample = Join-Path $desktop '研究 & 开发\原件.txt'
[IO.File]::WriteAllText($sample,'sample')
$original = Join-Path $desktop '示例.url'
$copy = Join-Path $shortcuts '示例.url'
$badge = Join-Path $shortcuts 'SimpleDesk.StackPages.ico'
[IO.File]::WriteAllText($original, "[InternetShortcut]" + [Environment]::NewLine + "URL=https://example.invalid/")
$originalHash = (Get-FileHash -LiteralPath $original).Hash
$script:passed = 0

function Assert-LoginCheck([bool]$Ok,[string]$Name) {
    if (!$Ok) { throw "FAIL $Name" }
    $script:passed++
    "PASS $script:passed $Name"
}
function Wait-LoginState([scriptblock]$Check) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        if (& $Check) { return }
        Start-Sleep -Milliseconds 125
    } while ($timer.Elapsed.TotalSeconds -lt 15)
    throw "Timeout waiting for $Check"
}
function Get-LoginProcess {
    Get-Process -Name VerifyDesktop -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -in @($a,$b) }
}
function Get-LoginWindows {
    $condition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::ProcessIdProperty,$script:main.Id)
    [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$condition)
}
function Assert-QuietLogin {
    # Allow the dispatcher to process second-instance events and idle setup requests.
    Start-Sleep -Milliseconds 700
    $windows = @(Get-LoginWindows)
    $widget = $windows | Where-Object { $_.Current.Name -eq '简桌' } | Select-Object -First 1
    Assert-LoginCheck ($null -ne $widget -and !($windows | Where-Object {
        $_.Current.Name -match '一键部署|一键复原'
    })) 'desktop widget present without a setup or undo window'
    $script:widgetWidth = $widget.Current.BoundingRectangle.Width
}
function Start-LoginInstance([string]$File,[switch]$Startup) {
    $options = @{FilePath=$File; PassThru=$true; WindowStyle='Hidden'}
    if ($Startup) { $options.ArgumentList='--startup' }
    $script:main = Start-Process @options
    Wait-LoginState {
        if ($script:main.HasExited) { throw "Main process exited with code $($script:main.ExitCode)" }
        @(Get-LoginProcess).Count -eq 2 -and
            @(Get-LoginWindows | Where-Object { $_.Current.Name -eq '简桌' }).Count -gt 0
    }
    Assert-QuietLogin
}
function Invoke-LoginCommand([string]$File,[string]$Argument) {
    $command = Start-Process -FilePath $File -ArgumentList $Argument -WindowStyle Hidden -PassThru
    if (!$command.WaitForExit(10000) -or $command.ExitCode -ne 0) { throw "Failed command $Argument" }
    if ($Argument -eq '--exit') { Wait-LoginState { @(Get-LoginProcess).Count -eq 0 } }
}
function Assert-LoginLink([string]$Target) {
    Wait-LoginState { [IO.File]::Exists($link) }
    # Read only the sandbox shortcut. Never save or execute it.
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    Assert-LoginCheck ($shortcut.TargetPath -eq $Target -and $shortcut.Arguments -ceq '--startup') "login shortcut targets $Target"
}
function Test-LoginRestored {
    !([IO.File]::Exists($plan) -or [IO.File]::Exists($hidden) -or
      [IO.File]::Exists($link) -or [IO.Directory]::Exists($shortcuts))
}

"Sandbox $root"
try {
    Start-LoginInstance $a
    Assert-LoginLink $a
    Assert-LoginCheck ([IO.File]::Exists($hidden) -and [IO.File]::Exists($plan) -and
        [IO.Directory]::Exists($shortcuts)) 'first normal launch deploys automatically'
    $saved = (Get-FileHash -LiteralPath $plan).Hash
    Assert-LoginCheck ((Get-FileHash -LiteralPath $copy).Hash -eq $originalHash -and
        (Get-FileHash -LiteralPath $original).Hash -eq $originalHash) 'physical copy on first deployment without modifying original'
    Assert-LoginCheck ([IO.File]::Exists($badge) -and
        [IO.File]::ReadAllText((Join-Path $shortcuts 'desktop.ini')).Contains('IconResource=SimpleDesk.StackPages.ico,0')) 'folder uses the embedded pages icon'
    $stamp = [IO.File]::GetCreationTimeUtc($copy)
    $added = Join-Path $desktop '稍后加入.url'
    [IO.File]::WriteAllText($added,'later')
    Invoke-LoginCommand $a '--exit'
    Assert-LoginCheck (![IO.File]::Exists($hidden) -and [IO.File]::Exists($plan) -and
        [IO.File]::Exists($link)) 'normal exit restores icons and keeps deployment and login'

    Start-LoginInstance $a -Startup
    Assert-LoginCheck ([IO.File]::GetCreationTimeUtc($copy) -eq $stamp -and
        ![IO.File]::Exists((Join-Path $shortcuts '稍后加入.url'))) 'login does not repeat the import'
    Assert-LoginCheck ([IO.File]::Exists($hidden) -and (Get-FileHash -LiteralPath $plan).Hash -eq $saved) 'login resumes the original plan'
    $originalIds = @(Get-LoginProcess | Select-Object -ExpandProperty Id | Sort-Object)
    $collapsedWidth = $script:widgetWidth
    Invoke-LoginCommand $b '--startup'
    Assert-QuietLogin
    Assert-LoginCheck ($collapsedWidth -gt 0 -and $script:widgetWidth -eq $collapsedWidth) 'duplicate login does not expand the widget'
    $currentIds = @(Get-LoginProcess | Select-Object -ExpandProperty Id | Sort-Object)
    Assert-LoginCheck ($currentIds.Count -eq 2 -and ! (Compare-Object $originalIds $currentIds)) 'duplicate login keeps the same main and helper'
    if ($script:main.Path -ne $a) { throw 'Unexpected process path.' }
    $script:main.Kill()
    Wait-LoginState { @(Get-LoginProcess).Count -eq 0 }
    Assert-LoginCheck (![IO.File]::Exists($hidden) -and [IO.File]::Exists($plan)) 'helper restores icons after main process loss'

    Start-LoginInstance $b
    Assert-LoginLink $a
    Assert-LoginCheck ([IO.File]::Exists($hidden) -and (Get-FileHash -LiteralPath $plan).Hash -eq $saved) 'copy B reuses the same account and plan'
    $helper = Get-LoginProcess | Where-Object { $_.Id -ne $script:main.Id }
    if (@($helper).Count -ne 1 -or $helper.Path -ne $b) { throw 'Unexpected helper process.' }
    $helper.Kill()
    Wait-LoginState { ![IO.File]::Exists($hidden) }
    Assert-LoginCheck (!$script:main.HasExited -and [IO.File]::Exists($plan)) 'main restores icons after helper loss'
    Invoke-LoginCommand $b '--exit'

    # Temporarily move only our sandbox copy to exercise a broken login target.
    $parked = "$a.saved"
    [IO.File]::Move($a,$parked)
    try {
        Start-LoginInstance $b
        Assert-LoginLink $b
    } finally { [IO.File]::Move($parked,$a) }
    Invoke-LoginCommand $a '--restore'
    Wait-LoginState { Test-LoginRestored }
    Assert-LoginCheck (Test-LoginRestored) 'cross-copy undo removes default login and deployment'
    Assert-LoginCheck ((Get-FileHash -LiteralPath $original).Hash -eq $originalHash -and
        [IO.File]::ReadAllText($added) -eq 'later') 'original and later shortcuts survive undo'
    Invoke-LoginCommand $b '--exit'
    Start-LoginInstance $a
    Assert-LoginCheck (Test-LoginRestored) 'manual relaunch after undo does not redeploy or enable login'
    Invoke-LoginCommand $a '--exit'
    Assert-LoginCheck ([IO.File]::ReadAllText($sample) -ceq 'sample' -and
        ([int][IO.File]::GetAttributes([IO.Path]::GetDirectoryName($sample)) -band 6) -eq 0) 'sample file and folder visibility preserved'
    "TOTAL $script:passed passed"
} finally {
    foreach ($process in Get-LoginProcess) {
        if (!$process.HasExited -and $process.Path -in @($a,$b)) {
            $process.Kill()
            [void]$process.WaitForExit(5000)
        }
    }
}
