# Gera o LightzBot.exe com o compilador que ja vem no Windows. Nao instala nada.
$ErrorActionPreference = 'Stop'
$p = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fontes = Get-ChildItem "$p\codigo\*.cs" | ForEach-Object { $_.FullName }
& $csc /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ "/out:$p\LightzBot.exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll $fontes
if ($LASTEXITCODE -ne 0) { throw 'A compilacao falhou.' }
