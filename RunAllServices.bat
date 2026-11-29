@echo off
setlocal enabledelayedexpansion
title Pharmacy Management System - Unified Launcher
echo =====================================================================
echo  PHARMACY MANAGEMENT SYSTEM - .NET 10 LAUNCHER
echo  (5 Isolated Microservices + YARP API Gateway)
echo =====================================================================
echo.

:: 1. Preliminary check for SQL Server default instance
echo [Check] Verifying local SQL Server service...
sc.exe query MSSQLSERVER >nul 2>&1
if errorlevel 1 goto SQL_NOT_FOUND

echo [OK] SQL Server default instance (MSSQLSERVER) detected.
goto SQL_CHECK_DONE

:SQL_NOT_FOUND
echo [WARNING] SQL Server service MSSQLSERVER was not found.
echo Please check whether SQL Server / LocalDB is installed.

:SQL_CHECK_DONE
echo.

:: 2. Launch AuthService (Port 5001)
echo [1/6] Starting AuthService on port 5001...
start "AuthService (Port 5001)" cmd /k "dotnet run --project src\Services\AuthService"

:: 3. Launch InventoryService (Port 5002)
echo [2/6] Starting InventoryService on port 5002...
start "InventoryService (Port 5002)" cmd /k "dotnet run --project src\Services\InventoryService"

:: 4. Launch OrderService (Port 5003)
echo [3/6] Starting OrderService on port 5003...
start "OrderService (Port 5003)" cmd /k "dotnet run --project src\Services\OrderService"

:: 5. Launch PaymentService (Port 5004)
echo [4/6] Starting PaymentService on port 5004...
start "PaymentService (Port 5004)" cmd /k "dotnet run --project src\Services\PaymentService"

:: 6. Launch SaleReportService (Port 5005)
echo [5/6] Starting SaleReportService on port 5005...
start "SaleReportService (Port 5005)" cmd /k "dotnet run --project src\Services\SaleReportService"

:: 7. Launch YARP API Gateway (Port 5000)
echo [6/6] Starting YARP API Gateway on port 5000...
start "ApiGateway (Port 5000)" cmd /k "dotnet run --project src\ApiGateway"

echo.
echo Waiting for YARP API Gateway to become ready on http://localhost:5000...
set /a retries=0
:WAIT_GATEWAY
set /a retries+=1
curl.exe -fsS http://localhost:5000/health/ready >nul 2>&1
if not errorlevel 1 goto GATEWAY_READY
if !retries! geq 20 goto GATEWAY_READY
timeout /t 1 /nobreak >nul
goto WAIT_GATEWAY

:GATEWAY_READY
echo.
echo =====================================================================
echo  ALL 5 MICROSERVICES AND YARP GATEWAY ARE STARTING!
echo  OPENING SINGLE UNIFIED SWAGGER UI AT: http://localhost:5000/swagger
echo =====================================================================
start "" "http://localhost:5000/swagger"

echo.
echo Press any key to exit this launcher window (microservices will continue running).
pause >nul
exit /b 0
