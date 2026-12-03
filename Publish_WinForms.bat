@echo off
REM ==========================================================================
REM  Project Foreman (WinForms) - tek tikla calistirilabilir EXE olusturma
REM  Gelistiren: Berkay Tuncdemir
REM  Cikti : bu klasordeki Publish\ProjectForeman.WinForms.exe
REM  Ek    : masaustune "Project Foreman" kisayolu (PowerShell gerekmez)
REM  Gerek : .NET 8 SDK (publish ve "Arayuz Olustur ve Calistir (.exe)" ozelligi icin)
REM  Not   : Kaynak dosyalara ve testlere dokunmaz; yalnizca Publish\ klasorune yazar.
REM ==========================================================================
chcp 65001 >nul
setlocal
cd /d "%~dp0"
title Project Foreman - EXE oluşturma

echo.
echo  ============================================================
echo   Project Foreman — tek tıkla çalıştırılabilir EXE
echo   Berkay Tunçdemir tarafından geliştirilmiştir • Geliştirme Aşamasında
echo  ============================================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [HATA] .NET 8 SDK bulunamadı. https://dotnet.microsoft.com/download/dotnet/8.0 adresinden kurun.
    pause
    exit /b 1
)

REM "Arayuz Olustur ve Calistir (.exe)" ozelligi uretilen projeyi dotnet build ile derler: calisma zamaninda .NET 8 SDK gerekir
dotnet --list-sdks | findstr /R /B /C:"8\." >nul
if errorlevel 1 (
    echo [HATA] .NET 8 SDK bulunamadı: dotnet --list-sdks listesinde 8.x sürümü yok.
    echo        https://dotnet.microsoft.com/download/dotnet/8.0 adresinden .NET 8 SDK kurun.
    pause
    exit /b 1
)

if not exist "ProjectForeman.WinForms\ProjectForeman.WinForms.csproj" (
    echo [HATA] Bu dosya Foreman_WinForms klasörünün kökünde çalıştırılmalı.
    pause
    exit /b 1
)

set "OUT=%~dp0Publish"
echo [1/2] Uygulama derleniyor ve Publish klasörüne çıkarılıyor...
echo       (İlk çalıştırmada NuGet paketleri indirilebilir; birkaç dakika sürebilir.)
echo.
dotnet publish "ProjectForeman.WinForms\ProjectForeman.WinForms.csproj" -c Release -o "%OUT%" -nologo
if errorlevel 1 (
    echo.
    echo [HATA] dotnet publish başarısız oldu. Yukarıdaki hata satırlarını kontrol edin.
    pause
    exit /b 1
)

if not exist "%OUT%\ProjectForeman.WinForms.exe" (
    echo [HATA] ProjectForeman.WinForms.exe oluşmadı: %OUT%
    pause
    exit /b 1
)

echo.
echo [2/2] Masaüstüne "Project Foreman" kısayolu oluşturuluyor...
set "VBS=%TEMP%\pf_kisayol_%RANDOM%%RANDOM%.vbs"
> "%VBS%"  echo Set sh = CreateObject("WScript.Shell")
>> "%VBS%" echo Set k = sh.CreateShortcut(sh.SpecialFolders("Desktop") ^& "\Project Foreman.lnk")
>> "%VBS%" echo k.TargetPath = WScript.Arguments(0) ^& "\ProjectForeman.WinForms.exe"
>> "%VBS%" echo k.WorkingDirectory = WScript.Arguments(0)
>> "%VBS%" echo k.IconLocation = WScript.Arguments(0) ^& "\ProjectForeman.WinForms.exe,0"
>> "%VBS%" echo k.Description = "Project Foreman"
>> "%VBS%" echo k.Save
cscript //nologo "%VBS%" "%OUT%"
if errorlevel 1 (
    echo [UYARI] Kısayol oluşturulamadı. EXE'yi Publish klasöründen elle açabilirsiniz.
) else (
    echo       Masaüstü kısayolu hazır: Project Foreman
)
del "%VBS%" >nul 2>nul

echo.
echo  TAMAMLANDI
echo  EXE : %OUT%\ProjectForeman.WinForms.exe
echo  Çalıştırmak için masaüstündeki "Project Foreman" kısayoluna çift tıklayın.
echo  (Bu bilgisayarda .NET 8 Desktop Runtime veya .NET 8 SDK kurulu olmalıdır.)
echo  "Arayüz Oluştur ve Çalıştır (.exe)" özelliği ayrıca .NET 8 SDK ister; üretilen uygulamalar
echo  Belgeler\ProjectForeman\Çıktılar\Uygulama_Paketi altında oluşturulur.
echo.
start "" explorer "%OUT%"
pause
endlocal
