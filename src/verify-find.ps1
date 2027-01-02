# Run in an isolated Windows test desktop. Only an explicitly built sample executable is accepted.
param([Parameter(Mandatory=$true)][string]$WorkRoot)
$WorkRoot=(Resolve-Path -LiteralPath $WorkRoot -ErrorAction Stop).ProviderPath
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationTypes,UIAutomationClient,WindowsBase
$root=Join-Path $WorkRoot ('Preview-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
$source=Join-Path $WorkRoot '简桌体验版.exe'
$exe=Join-Path $root '简桌体验版.exe'
if([Reflection.AssemblyName]::GetAssemblyName($source).Name -ne '简桌体验版'){throw 'expected preview-only binary'}
Copy-Item -LiteralPath $source -Destination $exe
$profile=Join-Path $root '体验会话'
$area=Join-Path $profile '体验区'
$passed=0
$main=$null
function Test-PreviewState($ok,$title){
 if(!$ok){throw ('FAIL '+$title)}
 $script:passed++
 "PASS $script:passed $title"
}
function Find-PreviewWindow($title){
 $query=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$script:main.Id)
 $windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$query)
 foreach($top in $windows){
   if($top.Current.Name -eq $title){return $top}
   $nested=$top.FindAll([Windows.Automation.TreeScope]::Descendants,$query) |
    Where-Object {$_.Current.ClassName -eq 'Window' -and $_.Current.Name -eq $title} | Select-Object -First 1
   if($null -ne $nested){return $nested}
 }
}
function Get-PreviewElement($title,$name,$class='Button'){
 $w=Find-PreviewWindow $title
 if($null -eq $w){return $null}
 $w.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) |Where-Object {
  $_.Current.ClassName -eq $class -and $_.Current.Name -like $name} | Select-Object -First 1
}
function Wait-PreviewElement($title,$name,$class='Button'){
 for($i=0;$i -lt 55;$i++){
   $el=Get-PreviewElement $title $name $class
   if($null -ne $el){return $el}
   Start-Sleep -Milliseconds 140
 }
 throw "Missing $title / $name / $class"
}
function Invoke-PreviewButton($title,$name){
 $el=Wait-PreviewElement $title $name
 if(!$el.Current.IsEnabled){throw "Disabled $name"}
 $el.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 Start-Sleep -Milliseconds 390
}
function Start-PreviewSession{
 $timer=[Diagnostics.Stopwatch]::StartNew()
 $script:main=Start-Process -FilePath $exe -WorkingDirectory $root -WindowStyle Hidden -PassThru
 $null=Wait-PreviewElement '桌面待归组' '刷新'
 $timer.Stop()
 'Launch until UI Automation sees the refresh button (ms) '+$timer.ElapsedMilliseconds
}
function Stop-PreviewSession{
 if(!$script:main -or $script:main.HasExited){return}
 $stop=Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -PassThru
 if(!$stop.WaitForExit(10000)){throw 'exit request timed out'}
 if(!$script:main.WaitForExit(12000)){throw 'sample application did not exit'}
}
function Get-PreviewAction($name){
 $pidQuery=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$script:main.Id)
 $nameQuery=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$name)
 foreach($window in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,$pidQuery)){
   $result=$window.FindFirst([Windows.Automation.TreeScope]::Descendants,$nameQuery)
   if($null -ne $result){return $result}
 }
}
function Get-PreviewHashes{
 (Get-ChildItem -LiteralPath $area -File -Force|Sort-Object Name|ForEach-Object {$_.Name+' '+(Get-FileHash -LiteralPath $_.FullName).Hash+' '+$_.LastWriteTimeUtc.Ticks}) -join '|'
}
try{
 "Sample-only build "+(Get-FileHash -LiteralPath $exe).Hash
 Start-PreviewSession
 $first=Wait-PreviewElement '桌面待归组' '课堂报告.txt' 'CheckBox'
 $second=Wait-PreviewElement '桌面待归组' '答辩提纲.txt' 'CheckBox'
 $before=Get-PreviewHashes
 Test-PreviewState ((Test-Path -LiteralPath $area) -and !(Test-Path -LiteralPath "$profile\本地数据\一键部署.bin") -and !(Test-Path -LiteralPath "$profile\启动\简桌.lnk") -and !(Test-Path -LiteralPath "$root\本地数据")) 'plain launch starts in demo, no deployment or login item'
 Test-PreviewState (!(Wait-PreviewElement '桌面待归组' '归到“课程”').Current.IsEnabled) 'group action disabled without selection'
 $first.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
 $second.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
 $field=Wait-PreviewElement '桌面待归组' '筛选待归组文件' 'TextBox'
 $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('课堂')
 Start-Sleep -Milliseconds 250
 Test-PreviewState (!(Wait-PreviewElement '桌面待归组' '归到“课程”').Current.IsEnabled) 'selection hidden by filter is protected'
 Invoke-PreviewButton '桌面待归组' '清空筛选'
 $lock=[IO.File]::Open((Join-Path $area '答辩提纲.txt'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
 try{
   Invoke-PreviewButton '桌面待归组' '归到“课程”'
   $null=Wait-PreviewElement '桌面待归组' '未归组。*答辩提纲.txt' 'TextBlock'
   Test-PreviewState (!(Test-Path -LiteralPath "$profile\本地数据\分组收藏.bin") -and (Get-PreviewElement '桌面待归组' '课堂报告.txt' 'CheckBox')) 'one locked file reports its name, no partial record'
 }finally{$lock.Dispose()}
 Invoke-PreviewButton '桌面待归组' '归到“课程”'
 $null=Wait-PreviewElement '桌面待归组' '查看分组'
 Test-PreviewState (!(Get-PreviewElement '桌面待归组' '课堂报告.txt' 'CheckBox') -and (Test-Path -LiteralPath "$profile\本地数据\分组收藏.bin")) 'two files removed from loose list after save'
 Invoke-PreviewButton '桌面待归组' '查看分组'
 $null=Wait-PreviewElement '简桌体验版' '课堂报告.txt'
 Test-PreviewState ($null -ne (Get-PreviewElement '简桌体验版' '答辩提纲.txt')) 'view group displays both files'
 Invoke-PreviewButton '简桌体验版' '项目'
 $q=Wait-PreviewElement '简桌体验版' '搜索文件和文件夹' 'TextBox'
 $q.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('课堂报告')
 Start-Sleep -Milliseconds 180
 Test-PreviewState ($null -eq (Get-PreviewElement '简桌体验版' '课堂报告.txt*')) 'wrong group has no hit'
 Invoke-PreviewButton '简桌体验版' '搜全部分组'
 $found=Wait-PreviewElement '简桌体验版' '课堂报告.txt，课程，*'
 Test-PreviewState ($found.Current.Name.EndsWith('体验区\课堂报告.txt')) 'all groups identifies the selected sample path'
 Invoke-PreviewButton '简桌体验版' '只搜本组'
 Test-PreviewState ($null -eq (Get-PreviewElement '简桌体验版' '课堂报告.txt*')) 'return keeps query in original group'
 Test-PreviewState ((Get-PreviewHashes) -ceq $before) 'files, hashes and write times preserved'
 Invoke-PreviewButton '简桌体验版' '更多选项'
 $quit=Get-PreviewAction '退出体验版'
 Test-PreviewState ($null -ne $quit -and !(Get-PreviewAction '一键部署') -and !(Get-PreviewAction '开启开机自启动')) 'sample-only menu identifies exit and excludes real setup'
 $quit.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 Test-PreviewState ($main.WaitForExit(10000) -and $main.ExitCode -eq 0) 'exit from sample menu'

 Stop-PreviewSession
 Test-PreviewState (!(Test-Path -LiteralPath "$profile\本地数据\恢复记录.bin")) 'normal shutdown restores demo directories'
 Start-PreviewSession
 $null=Wait-PreviewElement '桌面待归组' '保留在外的示例.txt' 'CheckBox'
 Test-PreviewState (!(Get-PreviewElement '桌面待归组' '课堂报告.txt' 'CheckBox') -and !(Get-PreviewElement '桌面待归组' '答辩提纲.txt' 'CheckBox')) 'restart reads the saved references'
 Invoke-PreviewButton '桌面待归组' '刷新'
 $null=Wait-PreviewElement '桌面待归组' '保留在外的示例.txt' 'CheckBox'
 Test-PreviewState ((Get-PreviewHashes) -ceq $before) 'manual refresh is read-only'
 Invoke-PreviewButton '桌面待归组' '关闭'
 Stop-PreviewSession
 "TOTAL $passed passed"
} catch {
 foreach($win in '桌面待归组','简桌体验版'){
   $w=Find-PreviewWindow $win
   if($w){
     $w.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) |ForEach-Object {
       $_.Current.ClassName+' '+$_.Current.Name
     }|Out-File -FilePath (Join-Path $root "$win-debug.txt") -Encoding utf8
   }
 }
 throw
} finally{
 if($main -and !$main.HasExited){
   try{Stop-PreviewSession}catch{if(!$main.HasExited -and $main.Path -eq $exe){$main.Kill();$null=$main.WaitForExit(4000)}}
 }
}
