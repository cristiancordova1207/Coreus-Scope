# Compila Coreus Scope.exe con el compilador de C# que trae Windows (.NET Framework 4)
Set-Location $PSScriptRoot
$res = Get-ChildItem sfx\*.wav | ForEach-Object { "/resource:sfx\$($_.Name),$($_.Name)" }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /nowarn:649 /define:SCOPE "/out:Coreus Scope.exe" /win32icon:coreus.ico /resource:logo.png,logo.png @res /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll CoreusHWID.cs CoreusCrosshair.cs CoreusScope.cs
