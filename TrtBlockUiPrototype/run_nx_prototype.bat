@echo off
setlocal
rem TRT Block UI prototype test launcher (experimental; does not change production config)
rem Close ALL NX/TRT windows first. If any ugraf.exe is still running this bat refuses to start.
rem Optional: force the target MillUserDefined op (otherwise: env TRT_PROTO_OP -> GetCamExitObject -> last MillUserDefined)
rem set "TRT_PROTO_OP=TRT_OP_9"

tasklist /FI "IMAGENAME eq ugraf.exe" 2>NUL | find /I "ugraf.exe" >NUL
if not errorlevel 1 (
  echo.
  echo [ERROR] NX ^(ugraf.exe^) is already running.
  echo Close ALL NX windows first ^(including any old Test1_ui window^), then run this bat again.
  echo.
  pause
  exit /b 1
)

set "TRT_PROTO_DIR=E:\APP\TRTrajectory\TRT1\TrtBlockUiPrototype"
set "TRT_RUNTIME_DIR=%TRT_PROTO_DIR%\bin\Designcenter2606"
set "TRT_STAGE_DIR=%TRT_PROTO_DIR%\bin\Designcenter2606_next"

rem Builds made while NX is running go to ..._next (the loaded DLL is locked). Move it in now, with NX closed.
if exist "%TRT_STAGE_DIR%\TrtBlockUiPrototype.dll" (
  echo Updating runtime DLL from staging output ...
  move /Y "%TRT_STAGE_DIR%\TrtBlockUiPrototype.dll" "%TRT_RUNTIME_DIR%\" >NUL
  if errorlevel 1 (
    echo [ERROR] Could not move the prototype DLL into %TRT_RUNTIME_DIR%.
    pause
    exit /b 1
  )
  move /Y "%TRT_STAGE_DIR%\TrajEditor.dlx" "%TRT_RUNTIME_DIR%\" >NUL
  if errorlevel 1 (
    echo [ERROR] Could not move TrajEditor.dlx into %TRT_RUNTIME_DIR%.
    pause
    exit /b 1
  )
)

set "TRT_UDOP=%TRT_RUNTIME_DIR%\TrtBlockUiPrototype.dll"
set "TRT_TEST_PART=E:\APP\TRTrajectory\TRT1\Test\Test1_ui.prt"
set "UGII_CAM_TEMPLATE_SET_DIR=E:\APP\TRTrajectory\TRT1\TRT\Document\Tool\NX MACH\"
set "UGII_CAM_TEMPLATE_PART_METRIC_DIR=E:\APP\TRTrajectory\TRT1\TRT\Document\Tool\NX MACH\NewMode1\metric\"
set "UGII_CAM_DEFAULT_TYPE_TEMPLATE=E:\APP\TRTrajectory\TRT1\TRT\Document\Tool\NX MACH\cam_general.opt"

echo Launching a FRESH NX with TRT_UDOP = %TRT_UDOP%
echo Test ONLY in this new NX window. Do not use an older NX window that was already open.
if exist "%TRT_TEST_PART%" (
  echo Opening project test part: %TRT_TEST_PART%
  start "" "D:\Program Files\Siemens\Designcenter2606\NXBIN\ugraf.exe" "%TRT_TEST_PART%"
) else (
  echo [WARN] Project test part not found: %TRT_TEST_PART%
  echo Opening NX without a part.
  start "" "D:\Program Files\Siemens\Designcenter2606\NXBIN\ugraf.exe"
)
endlocal
