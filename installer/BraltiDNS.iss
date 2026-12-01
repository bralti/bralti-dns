; BraltiDNS v2.0 x64 Installer Script (Inno Setup 6.7.3+)
; UTF-8 without BOM

#if Ver < EncodeVer(6, 3, 0)
  #error Inno Setup 6.3.0 or later is required for UTF-8 script support.
#endif

[Setup]
AppId={{B48C3C8B-7A3D-4D9A-9D5E-19A72F8E4C01}
AppName=BraltiDNS
AppVersion=2.0.0
AppVerName=BraltiDNS 2.0.0
AppPublisher=Bralti
AppPublisherURL=https://bralti.com
AppSupportURL=https://bralti.com
AppUpdatesURL=https://bralti.com
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
PrivilegesRequired=admin
DefaultDirName={autopf}\BraltiDNS
DefaultGroupName=BraltiDNS
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=BraltiDNS-Setup-x64
AppMutex=Local\BraltiDNS_SingleInstance_v2
CloseApplications=force
CloseApplicationsFilter=*.exe
RestartApplications=no
SetupIconFile=..\src\icon.ico
UninstallDisplayIcon={app}\BraltiDNS.exe
UninstallDisplayName=BraltiDNS
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
VersionInfoVersion=2.0.0.0
VersionInfoCompany=Bralti
VersionInfoProductName=BraltiDNS
VersionInfoDescription=BraltiDNS Installer (x64)
MissingMessagesWarning=yes
NotRecognizedMessagesWarning=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[CustomMessages]
english.CreateDesktopShortcut=Create a &desktop shortcut
arabic.CreateDesktopShortcut=إنشاء اختصار على سطح المكتب
english.LaunchApp=Launch BraltiDNS
arabic.LaunchApp=تشغيل BraltiDNS
english.ErrStopLegacyService=Could not stop or remove the legacy GoodbyeDPI service within 10 seconds. Please close any running GoodbyeDPI processes and try again.
arabic.ErrStopLegacyService=تعذر إيقاف أو إزالة خدمة GoodbyeDPI القديمة خلال 10 ثوانٍ. يرجى إغلاق أي عمليات قيد التشغيل والمحاولة مرة أخرى.
english.ErrStopService=Could not stop the running BraltiDNS Service within 10 seconds. Please try again or restart Windows.
arabic.ErrStopService=تعذر إيقاف خدمة BraltiDNS خلال 10 ثوانٍ. يرجى المحاولة مرة أخرى أو إعادة تشغيل Windows.
english.ErrServiceConfig=Failed to configure BraltiDnsService (error code %1). Please retry installation as administrator.
arabic.ErrServiceConfig=تعذر تهيئة خدمة BraltiDnsService (رمز الخطأ %1). يرجى إعادة المحاولة كمسؤول.
english.ErrUninstallService=Could not cleanly stop and delete BraltiDnsService within 10 seconds (deletion pending). Please restart Windows to complete removal.
arabic.ErrUninstallService=تعذر إيقاف وحذف خدمة BraltiDnsService خلال 10 ثوانٍ. يرجى إعادة تشغيل Windows لإكمال الإزالة.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopShortcut}"; Flags: unchecked

[Files]
Source: "..\build\BraltiDNS.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\build\BraltiDnsService.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\build\BraltiDNS.Core.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\x86_64\goodbyedpi.exe"; DestDir: "{app}\x86_64"; Flags: ignoreversion
Source: "..\x86_64\WinDivert.dll"; DestDir: "{app}\x86_64"; Flags: ignoreversion
Source: "..\x86_64\WinDivert64.sys"; DestDir: "{app}\x86_64"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\BraltiDNS"; Filename: "{app}\BraltiDNS.exe"; IconFilename: "{app}\BraltiDNS.exe"
Name: "{autodesktop}\BraltiDNS"; Filename: "{app}\BraltiDNS.exe"; IconFilename: "{app}\BraltiDNS.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\BraltiDNS.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
    SC_MANAGER_CONNECT = $0001;
    SERVICE_QUERY_STATUS = $0004;
    SERVICE_START = $0010;
    SERVICE_STOP = $0020;
    SERVICE_DELETE = $00010000;

    SERVICE_CONTROL_STOP = $00000001;

    SERVICE_STOPPED = $00000001;
    SERVICE_START_PENDING = $00000002;
    SERVICE_STOP_PENDING = $00000003;
    SERVICE_RUNNING = $00000004;

    SERVICE_AUTO_START = 2;
    SERVICE_DEMAND_START = 3;

    ERROR_SERVICE_DOES_NOT_EXIST = 1060;
    ERROR_SERVICE_MARKED_FOR_DELETE = 1072;

    SCM_TIMEOUT_MS = 10000;
    SCM_POLL_INTERVAL_MS = 250;

    BRALTI_SERVICE_NAME = 'BraltiDnsService';
    LEGACY_SERVICE_NAME = 'GoodbyeDPI';
    APP_MUTEX_NAME = 'Local\BraltiDNS_SingleInstance_v2';
    RUN_KEY_PATH = 'Software\Microsoft\Windows\CurrentVersion\Run';
    RUN_VALUE_NAME = 'BraltiDNS';
    SERVICE_SDDL = 'D:(A;;CCDCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCRPWPLO;;;IU)';

type
    TServiceStatus = record
        dwServiceType: LongWord;
        dwCurrentState: LongWord;
        dwControlsAccepted: LongWord;
        dwWin32ExitCode: LongWord;
        dwServiceSpecificExitCode: LongWord;
        dwCheckPoint: LongWord;
        dwWaitHint: LongWord;
    end;

function OpenSCManagerW(lpMachineName: LongWord; lpDatabaseName: LongWord; dwDesiredAccess: LongWord): LongWord;
    external 'OpenSCManagerW@advapi32.dll stdcall';
function OpenServiceW(hSCManager: LongWord; lpServiceName: String; dwDesiredAccess: LongWord): LongWord;
    external 'OpenServiceW@advapi32.dll stdcall';
function CloseServiceHandle(hSCObject: LongWord): Bool;
    external 'CloseServiceHandle@advapi32.dll stdcall';
function QueryServiceStatus(hService: LongWord; var lpServiceStatus: TServiceStatus): Bool;
    external 'QueryServiceStatus@advapi32.dll stdcall';
function ControlService(hService: LongWord; dwControl: LongWord; var lpServiceStatus: TServiceStatus): Bool;
    external 'ControlService@advapi32.dll stdcall';
function StartServiceW(hService: LongWord; dwNumServiceArgs: LongWord; lpServiceArgVectors: LongWord): Bool;
    external 'StartServiceW@advapi32.dll stdcall';
function DeleteService(hService: LongWord): Bool;
    external 'DeleteService@advapi32.dll stdcall';

var
    UpgradeServiceExisted: Boolean;
    UpgradeStartType: LongWord;
    UpgradeWasRunning: Boolean;

function ServiceExists(const ServiceName: String; var CurrentState: LongWord): Boolean;
var
    hScm: LongWord;
    hSvc: LongWord;
    Status: TServiceStatus;
begin
    Result := False;
    CurrentState := 0;
    hScm := OpenSCManagerW(0, 0, SC_MANAGER_CONNECT);
    if hScm = 0 then
        Exit;

    try
        hSvc := OpenServiceW(hScm, ServiceName, SERVICE_QUERY_STATUS);
        if hSvc = 0 then
            Exit;

        try
            Result := True;
            if QueryServiceStatus(hSvc, Status) then
                CurrentState := Status.dwCurrentState;
        finally
            CloseServiceHandle(hSvc);
        end;
    finally
        CloseServiceHandle(hScm);
    end;
end;

function StopServiceBounded(const ServiceName: String; TimeoutMs: Integer): Boolean;
var
    hScm: LongWord;
    hSvc: LongWord;
    Status: TServiceStatus;
    Elapsed: Integer;
    Err: LongInt;
begin
    Result := False;
    hScm := OpenSCManagerW(0, 0, SC_MANAGER_CONNECT);
    if hScm = 0 then
        Exit;

    try
        hSvc := OpenServiceW(hScm, ServiceName, SERVICE_QUERY_STATUS or SERVICE_STOP);
        if hSvc = 0 then begin
            Err := DLLGetLastError;
            Result := (Err = ERROR_SERVICE_DOES_NOT_EXIST);
            Exit;
        end;

        try
            if not QueryServiceStatus(hSvc, Status) then
                Exit;

            if Status.dwCurrentState = SERVICE_STOPPED then begin
                Result := True;
                Exit;
            end;

            if Status.dwCurrentState <> SERVICE_STOP_PENDING then
                ControlService(hSvc, SERVICE_CONTROL_STOP, Status);

            Elapsed := 0;
            while Elapsed < TimeoutMs do begin
                Sleep(SCM_POLL_INTERVAL_MS);
                Elapsed := Elapsed + SCM_POLL_INTERVAL_MS;
                if QueryServiceStatus(hSvc, Status) then begin
                    if Status.dwCurrentState = SERVICE_STOPPED then begin
                        Result := True;
                        Exit;
                    end;
                end else begin
                    if DLLGetLastError = ERROR_SERVICE_DOES_NOT_EXIST then begin
                        Result := True;
                        Exit;
                    end;
                end;
            end;
        finally
            CloseServiceHandle(hSvc);
        end;
    finally
        CloseServiceHandle(hScm);
    end;
end;

function DeleteServiceBounded(const ServiceName: String; TimeoutMs: Integer): Boolean;
var
    hScm: LongWord;
    hSvc: LongWord;
    hProbe: LongWord;
    Elapsed: Integer;
    Err: LongInt;
begin
    Result := False;
    if not StopServiceBounded(ServiceName, TimeoutMs) then
        Exit;

    hScm := OpenSCManagerW(0, 0, SC_MANAGER_CONNECT);
    if hScm = 0 then
        Exit;

    try
        hSvc := OpenServiceW(hScm, ServiceName, SERVICE_DELETE or SERVICE_QUERY_STATUS);
        if hSvc = 0 then begin
            Err := DLLGetLastError;
            Result := (Err = ERROR_SERVICE_DOES_NOT_EXIST);
            Exit;
        end;

        if not DeleteService(hSvc) then begin
            Err := DLLGetLastError;
            if (Err <> ERROR_SERVICE_MARKED_FOR_DELETE) and (Err <> ERROR_SERVICE_DOES_NOT_EXIST) then begin
                CloseServiceHandle(hSvc);
                Exit;
            end;
        end;
        CloseServiceHandle(hSvc);

        Elapsed := 0;
        while Elapsed < TimeoutMs do begin
            hProbe := OpenServiceW(hScm, ServiceName, SERVICE_QUERY_STATUS);
            if hProbe = 0 then begin
                Err := DLLGetLastError;
                if Err = ERROR_SERVICE_DOES_NOT_EXIST then begin
                    Result := True;
                    Exit;
                end;
            end else begin
                CloseServiceHandle(hProbe);
            end;

            Sleep(SCM_POLL_INTERVAL_MS);
            Elapsed := Elapsed + SCM_POLL_INTERVAL_MS;
        end;

        hProbe := OpenServiceW(hScm, ServiceName, SERVICE_QUERY_STATUS);
        if hProbe = 0 then begin
            if DLLGetLastError = ERROR_SERVICE_DOES_NOT_EXIST then
                Result := True;
        end else begin
            CloseServiceHandle(hProbe);
        end;
    finally
        CloseServiceHandle(hScm);
    end;
end;

function StartServiceBounded(const ServiceName: String; TimeoutMs: Integer): Boolean;
var
    hScm: LongWord;
    hSvc: LongWord;
    Status: TServiceStatus;
    Elapsed: Integer;
begin
    Result := False;
    hScm := OpenSCManagerW(0, 0, SC_MANAGER_CONNECT);
    if hScm = 0 then
        Exit;

    try
        hSvc := OpenServiceW(hScm, ServiceName, SERVICE_QUERY_STATUS or SERVICE_START);
        if hSvc = 0 then
            Exit;

        try
            if not StartServiceW(hSvc, 0, 0) then begin
                if QueryServiceStatus(hSvc, Status) then begin
                    if Status.dwCurrentState = SERVICE_RUNNING then begin
                        Result := True;
                        Exit;
                    end;
                end;
            end;

            Elapsed := 0;
            while Elapsed < TimeoutMs do begin
                if QueryServiceStatus(hSvc, Status) then begin
                    if Status.dwCurrentState = SERVICE_RUNNING then begin
                        Result := True;
                        Exit;
                    end;
                end;
                Sleep(SCM_POLL_INTERVAL_MS);
                Elapsed := Elapsed + SCM_POLL_INTERVAL_MS;
            end;
        finally
            CloseServiceHandle(hSvc);
        end;
    finally
        CloseServiceHandle(hScm);
    end;
end;

procedure StopGuiProcess;
var
    ResultCode: Integer;
    Elapsed: Integer;
begin
    if not CheckForMutexes(APP_MUTEX_NAME) then
        Exit;

    Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM BraltiDNS.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

    Elapsed := 0;
    while CheckForMutexes(APP_MUTEX_NAME) and (Elapsed < 2500) do begin
        Sleep(250);
        Elapsed := Elapsed + 250;
    end;

    if CheckForMutexes(APP_MUTEX_NAME) then
        Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM BraltiDNS.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function ExtractExePathFromRunValue(const RawValue: String): String;
var
    S: String;
    PosIdx: Integer;
begin
    S := Trim(RawValue);
    if S = '' then begin
        Result := '';
        Exit;
    end;

    if S[1] = '"' then begin
        Delete(S, 1, 1);
        PosIdx := Pos('"', S);
        if PosIdx > 0 then
            Result := Trim(Copy(S, 1, PosIdx - 1))
        else
            Result := Trim(S);
    end else begin
        PosIdx := Pos(' --', S);
        if PosIdx > 0 then
            Result := Trim(Copy(S, 1, PosIdx - 1))
        else begin
            PosIdx := Pos('.exe ', Lowercase(S));
            if PosIdx > 0 then
                Result := Trim(Copy(S, 1, PosIdx + 3))
            else
                Result := S;
        end;
    end;
end;

procedure CleanupLegacyRunKeyIfOutsideApp;
var
    RunVal: String;
    TargetExe: String;
    ActualExe: String;
begin
    if RegQueryStringValue(HKCU, RUN_KEY_PATH, RUN_VALUE_NAME, RunVal) then begin
        TargetExe := ExpandConstant('{app}\BraltiDNS.exe');
        ActualExe := ExtractExePathFromRunValue(RunVal);
        if CompareText(ActualExe, TargetExe) <> 0 then
            RegDeleteValue(HKCU, RUN_KEY_PATH, RUN_VALUE_NAME);
    end;
end;

function RunScCommand(const Params: String): Integer;
var
    ResultCode: Integer;
begin
    Result := -1;
    if Exec(ExpandConstant('{sys}\sc.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
        Result := ResultCode;
end;

function FindLegacyIniPath: String;
var
    Candidate: String;
begin
    Result := '';
    Candidate := ExpandConstant('{app}\braltidns_config.ini');
    if FileExists(Candidate) then begin
        Result := Candidate;
        Exit;
    end;

    Candidate := ExpandConstant('{pf32}\goodbyedpi-0.2.3rc3-turkey\braltidns_config.ini');
    if FileExists(Candidate) then
        Result := Candidate;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
    State: LongWord;
    StartDword: Cardinal;
begin
    Result := '';
    UpgradeServiceExisted := False;
    UpgradeStartType := SERVICE_DEMAND_START;
    UpgradeWasRunning := False;

    StopGuiProcess;

    if ServiceExists(LEGACY_SERVICE_NAME, State) then begin
        Log('Stopping and removing legacy GoodbyeDPI service...');
        if not DeleteServiceBounded(LEGACY_SERVICE_NAME, SCM_TIMEOUT_MS) then begin
            Result := CustomMessage('ErrStopLegacyService');
            Exit;
        end;
    end;

    if ServiceExists(BRALTI_SERVICE_NAME, State) then begin
        UpgradeServiceExisted := True;
        UpgradeWasRunning := (State = SERVICE_RUNNING) or (State = SERVICE_START_PENDING);

        if RegQueryDWordValue(HKLM, 'SYSTEM\CurrentControlSet\Services\' + BRALTI_SERVICE_NAME, 'Start', StartDword) then
            UpgradeStartType := StartDword;

        if State <> SERVICE_STOPPED then begin
            Log('Stopping existing BraltiDnsService for upgrade...');
            if not StopServiceBounded(BRALTI_SERVICE_NAME, SCM_TIMEOUT_MS) then begin
                Result := CustomMessage('ErrStopService');
                Exit;
            end;
        end;
    end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
    DataDir: String;
    ConfigJsonPath: String;
    LegacyIniPath: String;
    ServiceExe: String;
    StartMode: String;
    ExistingState: LongWord;
    ScCode: Integer;
    ResultCode: Integer;
begin
    if CurStep <> ssPostInstall then
        Exit;

    // 1. Create %ProgramData%\BraltiDNS and enforce least-privilege ACLs using locale-independent SIDs.
    DataDir := ExpandConstant('{commonappdata}\BraltiDNS');
    ForceDirectories(DataDir);
    Exec(
        ExpandConstant('{sys}\icacls.exe'),
        '"' + DataDir + '" /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*S-1-5-32-545:(OI)(CI)RX"',
        '',
        SW_HIDE,
        ewWaitUntilTerminated,
        ResultCode);
    if ResultCode <> 0 then
        SuppressibleMsgBox(FmtMessage(CustomMessage('ErrServiceConfig'), [IntToStr(ResultCode)]), mbError, MB_OK, IDOK);

    // 2. Migrate legacy braltidns_config.ini once via BraltiDnsService.exe --migrate-legacy-ini (Nit:2).
    ServiceExe := ExpandConstant('{app}\BraltiDnsService.exe');
    ConfigJsonPath := DataDir + '\service_config.json';
    if not FileExists(ConfigJsonPath) then begin
        LegacyIniPath := FindLegacyIniPath;
        if LegacyIniPath <> '' then begin
            Exec(
                ServiceExe,
                '--migrate-legacy-ini "' + LegacyIniPath + '"',
                ExpandConstant('{app}'),
                SW_HIDE,
                ewWaitUntilTerminated,
                ResultCode);
        end;
    end;

    // 3. Clean stale HKCU\...\Run\BraltiDNS pointing outside the installed {app}\BraltiDNS.exe.
    CleanupLegacyRunKeyIfOutsideApp;

    // 4. Install or update BraltiDnsService with dependencies, recovery policy, and hardened SDDL.
    if UpgradeServiceExisted and (UpgradeStartType = SERVICE_AUTO_START) then
        StartMode := 'auto'
    else
        StartMode := 'demand';

    if ServiceExists(BRALTI_SERVICE_NAME, ExistingState) then begin
        ScCode := RunScCommand(
            'config ' + BRALTI_SERVICE_NAME +
            ' binPath= "\"' + ServiceExe + '\""' +
            ' DisplayName= "BraltiDNS Service"' +
            ' start= ' + StartMode +
            ' depend= BFE/Tcpip');
    end else begin
        ScCode := RunScCommand(
            'create ' + BRALTI_SERVICE_NAME +
            ' binPath= "\"' + ServiceExe + '\""' +
            ' DisplayName= "BraltiDNS Service"' +
            ' start= ' + StartMode +
            ' depend= BFE/Tcpip');
    end;

    if ScCode <> 0 then begin
        SuppressibleMsgBox(FmtMessage(CustomMessage('ErrServiceConfig'), [IntToStr(ScCode)]), mbError, MB_OK, IDOK);
        Exit;
    end;

    RunScCommand('description ' + BRALTI_SERVICE_NAME + ' "BraltiDNS packet filtering and non-53 DNS protection service"');
    ScCode := RunScCommand('failure ' + BRALTI_SERVICE_NAME + ' reset= 86400 actions= restart/3000/restart/5000/restart/10000');
    if ScCode <> 0 then
        SuppressibleMsgBox(FmtMessage(CustomMessage('ErrServiceConfig'), [IntToStr(ScCode)]), mbError, MB_OK, IDOK);
    ScCode := RunScCommand('sdset ' + BRALTI_SERVICE_NAME + ' ' + SERVICE_SDDL);
    if ScCode <> 0 then
        SuppressibleMsgBox(FmtMessage(CustomMessage('ErrServiceConfig'), [IntToStr(ScCode)]), mbError, MB_OK, IDOK);

    if UpgradeWasRunning then
        StartServiceBounded(BRALTI_SERVICE_NAME, SCM_TIMEOUT_MS);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
    State: LongWord;
begin
    if CurUninstallStep <> usUninstall then
        Exit;

    StopGuiProcess;

    // Stop and delete BraltiDnsService with bounded 10s poll. NEVER delete WinDivert.
    if ServiceExists(BRALTI_SERVICE_NAME, State) then begin
        if not DeleteServiceBounded(BRALTI_SERVICE_NAME, SCM_TIMEOUT_MS) then
            SuppressibleMsgBox(CustomMessage('ErrUninstallService'), mbError, MB_OK, IDOK);
    end;

    RegDeleteValue(HKCU, RUN_KEY_PATH, RUN_VALUE_NAME);
end;
