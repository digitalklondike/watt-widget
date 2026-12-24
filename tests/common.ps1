# Loads the program into this PowerShell so its parts can be tried one by one.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$script:bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "{0}  {1}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what }
function Finish { "failed: $script:bad"; exit [int]($script:bad -gt 0) }
