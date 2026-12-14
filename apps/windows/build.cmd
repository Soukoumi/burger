@echo off
rem Fabrique Burger.exe (un seul fichier) avec le compilateur C# fourni avec Windows.
rem Il faut le SDK WebView2 (NuGet Microsoft.Web.WebView2) décompressé dans %WV2% et l'interface à la racine du dépôt.
cd /d "%~dp0"
if "%WV2%"=="" set WV2=%USERPROFILE%\dev\webview2\pkg
set ROOT=%~dp0..\..
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:icon.ico /win32manifest:app.manifest /out:Burger.exe ^
 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
 /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll" ^
 /r:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Graphics.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Security.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Storage.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.ApplicationModel.winmd" ^
 /r:"%WV2%\lib\net462\Microsoft.Web.WebView2.Core.dll" /r:"%WV2%\lib\net462\Microsoft.Web.WebView2.WinForms.dll" ^
 /resource:"%WV2%\lib\net462\Microsoft.Web.WebView2.Core.dll",bg/Microsoft.Web.WebView2.Core.dll ^
 /resource:"%WV2%\lib\net462\Microsoft.Web.WebView2.WinForms.dll",bg/Microsoft.Web.WebView2.WinForms.dll ^
 /resource:"%WV2%\runtimes\win-x64\native\WebView2Loader.dll",bg/WebView2Loader.dll ^
 /resource:"%ROOT%\index.html",bg/ui/index.html ^
 /resource:"%ROOT%\icon-192.png",bg/ui/icon-192.png ^
 /resource:"%ROOT%\icon-512.png",bg/ui/icon-512.png ^
 Burger.cs MainForm.cs Update.cs Volume.cs Badge.cs Games.cs Taskbar.cs Capture.cs Music.cs Store.cs Icone.cs Pipette.cs
