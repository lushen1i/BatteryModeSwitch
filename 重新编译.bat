@echo off
chcp 936 >nul
cd /d "%~dp0"
echo 正在编译 BatteryModeSwitch.exe ...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /win32icon:"app.ico" /out:"BatteryModeSwitch.exe" /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "BatteryModeSwitch.cs"
if errorlevel 1 (
  echo.
  echo 编译失败，请把上面的错误信息发给我。
) else (
  echo.
  echo 编译成功：BatteryModeSwitch.exe 已更新。
)
pause