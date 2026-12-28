param([Parameter(Mandatory=$true)][string]$WorkRoot,
      [string]$Executable=(Join-Path (Split-Path $PSScriptRoot -Parent) '简桌.exe'))
$ErrorActionPreference = 'Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Run with Windows PowerShell 5.1 (powershell.exe).'}
$source = [IO.Path]::GetFullPath($Executable)
if(!(Test-Path -LiteralPath $source -PathType Leaf)){throw 'Build the release executable first.'}
if ([version]([Diagnostics.FileVersionInfo]::GetVersionInfo($source).ProductVersion) -lt [version]'1.0.3') {
    throw 'This script requires the isolated --demo mode in SimpleDesk 1.0.3 or later.'
}
$root = Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ('Deck-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
$exe = Join-Path $root '简桌.exe'
Copy-Item -LiteralPath $source -Destination $exe
$preview = Join-Path $root '体验会话'
$journal = Join-Path $preview '本地数据\恢复记录.bin'
$demo = Join-Path $preview '体验区'
$script:passed = 0
function Assert-DeckCheck($ok,[string]$name){
    if(!$ok){throw ('FAIL '+$name)}
    $script:passed++
    "PASS $script:passed $name"
}
function Wait-DeckState([scriptblock]$predicate){
    for($i=0;$i -lt 80;$i++){
        if((& $predicate)){return}
        Start-Sleep -Milliseconds 125
    }
    throw ('Timeout waiting for '+$predicate.ToString())
}
function Get-DeckHiddenCount{
    if(!(Test-Path -LiteralPath $demo)){return -1}
    @(Get-ChildItem -LiteralPath $demo -Directory -Force | Where-Object {($_.Attributes -band 6) -eq 6}).Count
}
function Get-DeckProcesses{
    Get-Process -Name '简桌' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $exe}
}
function Start-DeckTest{
    $script:main=Start-Process -FilePath $exe -ArgumentList '--demo' -PassThru -WindowStyle Hidden
    Wait-DeckState { (Get-DeckHiddenCount) -eq 12 }
    Wait-DeckState { @(Get-DeckProcesses).Count -eq 2 }
}
function Stop-DeckTestProcess($p){
    if($p -and !$p.HasExited -and $p.Path -eq $exe){
        $p.Kill()
        [void]$p.WaitForExit(5000)
    }
}
function Get-DeckWindow{
    $cond=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$script:main.Id)
    [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$cond) |
      Where-Object {$_.Current.Name -eq '简桌'} | Select-Object -First 1
}
function Invoke-DeckButton([string]$name){
    $w=Get-DeckWindow
    $btn=$w.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) |
        Where-Object {$_.Current.Name -eq $name -and $_.Current.ClassName -eq 'Button'} | Select-Object -First 1
    if(!$btn){throw "Missing button: $name"}
    $btn.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    # FanView ignores category clicks until the 556 ms opening animation is complete.
    if($name -eq '展开菜单'){Start-Sleep -Milliseconds 800}
    else{Start-Sleep -Milliseconds 460}
}
Add-Type -AssemblyName UIAutomationTypes,UIAutomationClient,WindowsBase
"Sandbox $root"
"SHA256 "+(Get-FileHash -LiteralPath $exe).Hash
try{
    Start-DeckTest
    Assert-DeckCheck (!(Test-Path -LiteralPath "$root\本地数据") -and !(Test-Path -LiteralPath "$preview\本地数据\一键部署.bin") -and !(Test-Path -LiteralPath "$preview\启动\简桌.lnk")) 'preview isolates data and never deploys or registers for login'
    Assert-DeckCheck ((Test-Path -LiteralPath $journal) -and (Get-DeckHiddenCount) -eq 12) 'explicit demo starts with recovery record'
    Wait-DeckState {
        $deckWindow=Get-DeckWindow
        $null -ne $deckWindow -and $deckWindow.Current.BoundingRectangle.Width -gt 10 -and $deckWindow.Current.BoundingRectangle.Width -lt 180
    }
    # Wait for the main window and its click targets to finish layout. A second
    # window taking focus closes the fan as part of normal desktop behavior.
    Wait-DeckState {
        $deckWindow=Get-DeckWindow
        $all=$deckWindow.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)
        ($all | Where-Object {$_.Current.Name -eq '展开菜单' -and !$_.Current.IsOffscreen} | Measure-Object).Count -gt 0
    }
    # Wait through the initial desktop layer adjustment before capturing the baseline.
    Start-Sleep -Milliseconds 1150
    $outer=(Get-DeckWindow).Current.BoundingRectangle
    Invoke-DeckButton '展开菜单'
    Wait-DeckState {
        $deckWindow=Get-DeckWindow
        $all=$deckWindow.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)
        ($all | Where-Object {$_.Current.Name -eq '课程' -and !$_.Current.IsOffscreen} | Measure-Object).Count -eq 1
    }
    $fan=(Get-DeckWindow).Current.BoundingRectangle
    "Menu widths $($outer.Width) -> $($fan.Width)"
    Assert-DeckCheck ($fan.Width -gt $outer.Width -and $outer.Width -lt 180) 'idle flower opens into a fan'
    Start-Sleep -Milliseconds 320
    Invoke-DeckButton '课程'
    Wait-DeckState { (Get-DeckWindow).Current.BoundingRectangle.Width -gt $fan.Width }
    $inner=(Get-DeckWindow).Current.BoundingRectangle
    "List width $($inner.Width)"
    Assert-DeckCheck ($inner.Width -gt $fan.Width) 'expand through native automation peer'
    Invoke-DeckButton '收起菜单'
    Wait-DeckState { (Get-DeckWindow).Current.BoundingRectangle -eq $outer }
    Assert-DeckCheck ((Get-DeckWindow).Current.BoundingRectangle -eq $outer) 'collapse to original placement'
    Start-Process -FilePath $exe -ArgumentList '--demo' -Wait -WindowStyle Hidden
    Start-Sleep -Milliseconds 640
    Assert-DeckCheck (@(Get-DeckProcesses).Count -eq 2) 'second launch uses existing instance'
    Start-Process -FilePath $exe -ArgumentList '--demo','--restore' -Wait -WindowStyle Hidden
    Wait-DeckState { !(Test-Path -LiteralPath $journal) }
    Assert-DeckCheck ((Get-DeckHiddenCount) -eq 0) 'explicit restore'
    Stop-DeckTestProcess $main
    Wait-DeckState { @(Get-DeckProcesses).Count -eq 0 }
    Start-DeckTest
    Stop-DeckTestProcess $main
    Wait-DeckState { @(Get-DeckProcesses).Count -eq 0 }
    Assert-DeckCheck ((Get-DeckHiddenCount) -eq 0 -and !(Test-Path -LiteralPath $journal)) 'guard recovers after main process is killed'
    Start-DeckTest
    $helper=Get-DeckProcesses | Where-Object {$_.Id -ne $main.Id} | Select-Object -First 1
    Stop-DeckTestProcess $helper
    Wait-DeckState { !(Test-Path -LiteralPath $journal) }
    Assert-DeckCheck ((Get-DeckHiddenCount) -eq 0 -and !$main.HasExited) 'main recovers if helper is lost'
    Stop-DeckTestProcess $main
    Start-DeckTest
    $helper=Get-DeckProcesses | Where-Object {$_.Id -ne $main.Id} | Select-Object -First 1
    if($helper.Path -ne $exe -or $main.Path -ne $exe){throw 'Wrong process path'}
    $helper.Kill()
    $main.Kill()
    Wait-DeckState { @(Get-DeckProcesses).Count -eq 0 }
    if(Test-Path -LiteralPath $journal){
        Start-Process -FilePath $exe -ArgumentList '--demo','--restore' -Wait -WindowStyle Hidden
        Assert-DeckCheck ((Get-DeckHiddenCount) -eq 0 -and !(Test-Path -LiteralPath $journal)) 'offline journal recovery after both processes stop'
    }else{
        'SKIP simultaneous failure, normal guard recovery already ran'
    }
    "TOTAL $script:passed passed"
}finally{
    if($main -and !$main.HasExited){Stop-DeckTestProcess $main}
    Wait-DeckState { @(Get-DeckProcesses).Count -eq 0 }
    if(Test-Path -LiteralPath $journal){Start-Process -FilePath $exe -ArgumentList '--demo','--restore' -Wait -WindowStyle Hidden}
}
