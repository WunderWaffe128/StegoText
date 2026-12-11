@echo off
cd /d "%~dp0"
dotnet run --project Tests/StegoText.Tests.csproj
pause
