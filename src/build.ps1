param([string]$Destination = (Split-Path -Parent $PSScriptRoot), [switch]$Tests, [switch]$PreviewOnly)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
$refs = @('System','System.Core','System.Drawing','System.Security','System.Windows.Forms','System.Xaml','System.Xml','WPF\UIAutomationTypes','WPF\UIAutomationProvider','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/r:' + (Join-Path $fx ($_+'.dll')) }
$flags = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/warn:4','/warnaserror+',('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')))
$output = [IO.Path]::GetFullPath($Destination)
[void][IO.Directory]::CreateDirectory($output)
$files = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Where-Object Name -ne 'Tests.cs' | Select-Object -ExpandProperty FullName
$exe = Join-Path $output '简桌.exe'
if($PreviewOnly){
  if($Tests){throw 'Build the isolated preview separately from test executables.'}
  $exe = Join-Path $output '简桌体验版.exe'
  $flags += '/define:DECK_PREVIEW_ONLY'
}
$icon = Join-Path $PSScriptRoot 'Stack.ico'
$flags += '/resource:' + (Join-Path $PSScriptRoot 'StackPages.png') + ',Deck.StackPages.png'
$flags += '/resource:' + (Join-Path $PSScriptRoot 'PmosPlanet.png') + ',Deck.PmosPlanet.png'
if(Test-Path -LiteralPath $icon){ $flags += '/win32icon:' + $icon }
& $compiler @flags @refs /target:winexe "/out:$exe" @files
if($LASTEXITCODE){throw 'build failed'}
Write-Output $exe
if($Tests){
  $test = Join-Path $output 'DeckTests.exe'
  & $compiler @flags @refs /target:exe /define:DECK_TESTS /main:Deck.Tests "/out:$test" @files (Join-Path $PSScriptRoot 'Tests.cs')
  if($LASTEXITCODE){throw 'test build failed'}
  Write-Output $test
  $loginTest = Join-Path $output 'VerifyDesktop.exe'
  & $compiler @flags @refs /target:winexe /define:DECK_PROCESS_TESTS "/out:$loginTest" @files
  if($LASTEXITCODE){throw 'login test build failed'}
  Write-Output $loginTest
}
