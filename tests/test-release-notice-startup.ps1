param([Parameter(Mandatory=$true)][string]$SourceRoot,[Parameter(Mandatory=$true)][string]$OutputDir)
$ErrorActionPreference='Stop';[IO.Directory]::CreateDirectory($OutputDir)|Out-Null
$test=Join-Path $PSScriptRoot 'ReleaseNoticeStartupTests.cs';$src=Join-Path $SourceRoot 'src';$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319';$out=Join-Path $OutputDir 'ReleaseNoticeStartupTests.exe';$db=Join-Path $OutputDir ('fixture-'+[Guid]::NewGuid().ToString('N')+'.db')
$flags=@('/nologo','/target:exe','/platform:x64','/main:TrayLeaf.ReleaseNoticeStartupTests','/utf8output',('/out:'+$out),('/resource:'+(Join-Path $src 'MainWindow.xaml')+',TrayLeaf.MainWindow.xaml'))
foreach($dll in @('PresentationFramework','PresentationCore','WindowsBase')){$flags+='/r:'+(Join-Path $fx ('WPF\'+$dll+'.dll'))}
foreach($dll in @('System','System.Core','System.Management','System.Windows.Forms','System.Drawing','Microsoft.CSharp','System.Xaml','System.Web.Extensions')){$flags+='/r:'+(Join-Path $fx ($dll+'.dll'))}
foreach($name in @('TrayLeaf.ico','TrayLeaf.png','LinkedLaunch.png')){$flags+='/resource:'+(Join-Path $SourceRoot ('assets\'+$name))+',TrayLeaf.Assets.'+$name}
$flags+=@(Get-ChildItem -LiteralPath $src -Filter '*.cs'|ForEach-Object FullName);$flags+=$test;& (Join-Path $fx 'csc.exe') @flags;if($LASTEXITCODE){exit $LASTEXITCODE}
& $out $db;exit $LASTEXITCODE
