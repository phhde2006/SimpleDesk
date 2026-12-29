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

# Exercise cold starts in this process-test build only. All fixture links
# point to a non-action flag on this same isolated executable.
function Get-LoginControl([string]$windowName,[string]$itemName) {
    foreach($window in @(Get-LoginWindows)) {
        if($window.Current.Name -ne $windowName -and !($windowName -eq '简桌 · 一键复原' -and $window.Current.Name -eq '简桌')){continue}
        $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$itemName)
        $element=$window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
        if($element -and $element.Current.ProcessId -eq $script:main.Id){return $element}
    }
}
function Assert-PlanPreview([string]$caption) {
    Invoke-LoginCommand $b '--setup'
    $name='简桌 · 一键复原'
    Wait-LoginState { $null -ne (Get-LoginControl $name $caption) }
    Assert-LoginCheck ($null -eq (Get-LoginControl $name '将撤回 0 个文件夹入口')) $caption
    $close=Get-LoginControl $name '关闭'
    if(!$close -or $close.Current.ClassName -ne 'Button'){throw 'No owned close button'}
    $close.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-LoginState { $null -eq (Get-LoginControl $name $caption) }
}
function Test-FixtureButtons {
    foreach($name in @('文件资源管理器','快捷方式')+$script:pinNames) {
        $item=Get-LoginControl '简桌应用栏' $name
        if(!$item -or $item.Current.ClassName -ne 'Button'){return $false}
    }
    return $true
}
function Test-LockedStarts {
    $assembly=[Reflection.Assembly]::LoadFrom($a)
    if($assembly.Location -ne $a -or $assembly.GetName().Name -cne 'VerifyDesktop'){throw 'Unexpected assembly'}
    $flags=[Reflection.BindingFlags]'NonPublic,Static'
    $scope=$assembly.GetType('Deck.LaunchScope')
    if(!$scope.GetProperty('Isolated',$flags).GetValue($null,$null) -or
       $scope.GetMethod('AccountDirectory',$flags).Invoke($null,[string[]]@([IO.Path]::GetDirectoryName($a))) -ne $account -or
       $assembly.GetType('Deck.Store').GetField('Data',$flags).GetValue($null) -ne [IO.Path]::Combine($account,'本地数据')){throw 'Wrong account scope'}
    $script:pinNames=@('ColdOne','ColdTwo','ColdThree')
    $paths=@()
    $dir=Join-Path $account '测试入口'
    [void][IO.Directory]::CreateDirectory($dir)
    $shell=New-Object -ComObject WScript.Shell
    try {
        foreach($n in $script:pinNames) {
            $path=Join-Path $dir ($n+'.lnk')
            $ln=$shell.CreateShortcut($path)
            try {
                $ln.TargetPath=$a
                $ln.Arguments='--noninteractive-test-only-'+$n
                $ln.WorkingDirectory=[IO.Path]::GetDirectoryName($a)
                $ln.Save()
                $paths+=$path
            } finally {[void][Runtime.InteropServices.Marshal]::ReleaseComObject($ln)}
        }
    } finally {[void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)}
    $pins=$assembly.GetType('Deck.UserPins')
    $batch=New-Object 'object[]' 3
    $batch[0]=[string[]]$paths
    $null=$pins.GetMethod('AddMany',$flags).Invoke($null,$batch)
    $file=Join-Path $account '本地数据\自选入口.bin'
    $setting=Join-Path $account '本地数据\登录设置.bin'
    $sha=(Get-FileHash -LiteralPath $file).Hash
    $loginHash=(Get-FileHash -LiteralPath $setting).Hash
    Assert-LoginCheck ($pins.GetMethod('Saved',$flags).Invoke($null,@()).Count -eq 3) '3 pins saved through AddMany'
    foreach($fixture in @($file,$plan,$setting)) {
        $held=[IO.File]::Open($fixture,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
        try {
            Start-LoginInstance $a -Startup
            $ids=@(Get-LoginProcess | Select-Object -ExpandProperty Id | Sort-Object)
            if($fixture -eq $file) {
                Assert-LoginCheck (!(Test-FixtureButtons) -and [IO.File]::Exists($hidden)) 'locked pins leave deployed layout intact'
            } else {
                Assert-LoginCheck (![IO.File]::Exists($hidden)) 'no deployment while plan or preference is unavailable'
            }
            if($fixture -eq $plan){Assert-PlanPreview '部署记录未读完，入口数量未知'}
        } finally {$held.Dispose()}
        Wait-LoginState {[IO.File]::Exists($hidden) -and (Test-FixtureButtons)}
        Assert-LoginCheck ($sha -eq (Get-FileHash -LiteralPath $file).Hash -and
            $saved -eq (Get-FileHash -LiteralPath $plan).Hash -and $loginHash -eq (Get-FileHash -LiteralPath $setting).Hash) 'auto-read all 3 pins and layout after unlock without rewriting any record'
        Assert-PlanPreview '将撤回 4 个文件夹入口'
        Invoke-LoginCommand $b '--startup'
        Assert-QuietLogin
        $current=@(Get-LoginProcess | Select-Object -ExpandProperty Id | Sort-Object)
        Assert-LoginCheck ($current.Count -eq 2 -and !(Compare-Object $ids $current) -and (Test-FixtureButtons)) 'same widget and same guard after retry and duplicate login'
        Invoke-LoginCommand $a '--exit'
    }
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

    Test-LockedStarts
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
    $recovery = Join-Path $account '本地数据\桌面图标恢复.bin'
    $lock = [IO.File]::Open($recovery,'Open','Read','None')
    try {
        $script:main.Kill()
        if (!$script:main.WaitForExit(5000)) { throw 'Main did not exit' }
        Start-Sleep -Milliseconds 900
        Assert-LoginCheck (@(Get-LoginProcess).Count -eq 1 -and [IO.File]::Exists($hidden)) 'helper survives a busy journal after main loss'
    } finally { $lock.Dispose() }
    Wait-LoginState { @(Get-LoginProcess).Count -eq 0 }
    Assert-LoginCheck (![IO.File]::Exists($hidden) -and [IO.File]::Exists($plan)) 'helper restores icons after main process loss'

    Start-LoginInstance $b
    Assert-LoginLink $a
    Assert-LoginCheck ([IO.File]::Exists($hidden) -and (Get-FileHash -LiteralPath $plan).Hash -eq $saved) 'copy B reuses the same account and plan'
    $helper = Get-LoginProcess | Where-Object { $_.Id -ne $script:main.Id }
    if (@($helper).Count -ne 1 -or $helper.Path -ne $b) { throw 'Unexpected helper process.' }
    $lock = [IO.File]::Open($recovery,'Open','Read','None')
    try {
        $helper.Kill()
        if (!$helper.WaitForExit(5000)) { throw 'Helper did not exit' }
        Start-Sleep -Milliseconds 1600
        Assert-LoginCheck (!$script:main.HasExited -and [IO.File]::Exists($hidden) -and [IO.File]::Exists($recovery)) 'locked recovery after helper loss keeps the UI alive and the journal intact'
    } finally { $lock.Dispose() }
    Wait-LoginState { ![IO.File]::Exists($hidden) }
    Wait-LoginState { ![IO.File]::Exists($recovery) }
    Assert-LoginCheck (@(Get-LoginProcess).Count -eq 1 -and (Get-FileHash -LiteralPath $plan).Hash -eq $saved) 'unlock restores without redeploying or rewriting the plan'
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
