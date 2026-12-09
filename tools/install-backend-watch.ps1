#Requires -Version 5.1
<#
.SYNOPSIS
    Dang ky tac vu theo lich canh backend. Chay MOT LAN tren moi may.

.DESCRIPTION
    Thay cho loi tat `storechecking-backend.vbs` trong thu muc Startup, thu von chay
    `keep-backend-up.ps1 -Loop` — mot tien trinh `while($true)` song trong phien nguoi
    dung, va KHONG CO GI CANH CHINH NO.

    Do that ngay 2026-12-09: vong canh do chay lien tuc 43 ngay roi chet luc 17:43:47, may
    doc chet theo (Event log: "Application Hang - python.exe stopped interacting with
    Windows"), va tu do giong AI tat hon. May khong he khoi dong lai, khong he ngu — nen
    khong co gi bat no song lai, va nguoi dung chi thay "connection refused" mai mai.

    Tac vu theo lich thi khac han o MOT diem, va day la ca ly do doi:
    nguoi canh tro thanh DICH VU CUA WINDOWS, khong phai mot tien trinh. Moi luot la mot
    tien trinh song ~2 giay roi thoat. Mot luot treo hay bi giet thi luot sau VAN chay —
    khong con trang thai nao phai song sot qua nhieu tuan.

    Khong can quyen quan tri: tac vu chay bang token tuong tac cua chinh nguoi dang dang
    nhap, nen khong phai luu mat khau.

.PARAMETER IntervalMinutes
    2 phut, khong phai 5 nhu vong canh cu. Moi luot chi la mot GET /health cong hai lenh
    docker, nen gia re; con 5 phut la cua so toi da ma giong AI im sau khi may doc chet —
    do that thi nguoi dung gap dung cua so do.

.PARAMETER Remove
    Go tac vu va bat lai loi tat Startup cu.
#>
[CmdletBinding()]
param(
    [int]    $IntervalMinutes = 2,
    [string] $TaskName = 'StoreChecking backend watch',
    [switch] $Remove
)

$ErrorActionPreference = 'Continue'
$vbs     = Join-Path $PSScriptRoot 'check-backend-once.vbs'
$startup = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Startup\storechecking-backend.vbs'
$parked  = "$startup.disabled"

function Say([string]$t) { Write-Host $t }

if ($Remove) {
    & schtasks /delete /tn "$TaskName" /f
    if (Test-Path $parked) { Move-Item $parked $startup -Force; Say "Da bat lai loi tat Startup cu." }
    Say "Xong. Nho khoi dong lai may hoac chay loi tat do bang tay."
    return
}

if (-not (Test-Path $vbs)) { Say "Thieu $vbs"; exit 1 }

# StartBoundary dat o QUA KHU (nua dem hom nay) cong `Repetition` khong co `Duration`:
# tac vu chay NGAY roi lap mai mai. Neu chi dung LogonTrigger thi tren mot may dang dang
# nhap san — dung ca lan dau tien cai dat — no se khong chay gi ca cho toi lan dang nhap
# sau, va nguoi cai tuong da xong.
$start = (Get-Date -Format 'yyyy-MM-dd') + 'T00:05:00'
$me    = "$env:USERDOMAIN\$env:USERNAME"

$xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Canh backend StoreChecking: Docker, container, may doc tieng Anh (Kokoro), sao luu hang ngay. Moi $IntervalMinutes phut mot luot. Go bang: tools\install-backend-watch.ps1 -Remove</Description>
    <URI>\$TaskName</URI>
  </RegistrationInfo>
  <Triggers>
    <TimeTrigger>
      <Repetition>
        <Interval>PT${IntervalMinutes}M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
      <StartBoundary>$start</StartBoundary>
      <Enabled>true</Enabled>
    </TimeTrigger>
    <LogonTrigger>
      <Repetition>
        <Interval>PT${IntervalMinutes}M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
      <Enabled>true</Enabled>
      <UserId>$me</UserId>
      <Delay>PT30S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$me</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>wscript.exe</Command>
      <Arguments>"$vbs"</Arguments>
    </Exec>
  </Actions>
</Task>
"@

# UTF-16 vi chinh header XML khai vay, va schtasks doc theo header.
$tmp = Join-Path $env:TEMP 'storechecking-watch-task.xml'
$xml | Out-File -FilePath $tmp -Encoding Unicode -Force

& schtasks /create /tn "$TaskName" /xml "$tmp" /f
if ($LASTEXITCODE -ne 0) { Say "Dang ky tac vu HONG (ma $LASTEXITCODE). Khong go gi ca, loi tat Startup cu van nguyen."; exit 1 }
Remove-Item $tmp -ErrorAction SilentlyContinue
Say "Da dang ky tac vu '$TaskName', $IntervalMinutes phut mot luot."

# Chi go loi tat cu SAU KHI tac vu dang ky duoc. Go truoc ma dang ky hong thi may khong
# con gi canh ca — te hon han truoc khi lam gi.
#
# Doi tay sang `.disabled` chu khong xoa: go lai chi la doi ten tro lai, va file do la ban
# ghi duy nhat cua cach lam cu.
if (Test-Path $startup) {
    Move-Item $startup $parked -Force
    Say "Da tat loi tat Startup cu (doi ten thanh .disabled)."
} else {
    Say "Khong thay loi tat Startup cu, bo qua."
}

# Hai mechanism cung chay thi co luc hai may doc cung bat — Invoke-VoiceCheck khong co
# lock nhu Invoke-Check. Nen tat vong canh cu NGAY, dung doi lan khoi dong lai sau.
$old = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
         Where-Object { $_.CommandLine -and $_.CommandLine -like '*keep-backend-up*-Loop*' })
foreach ($p in $old) {
    try { Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop; Say ("Da tat vong canh cu dang chay (PID " + $p.ProcessId + ").") }
    catch { Say ("Khong tat duoc vong canh cu PID " + $p.ProcessId + ": " + $_.Exception.Message) }
}

& schtasks /run /tn "$TaskName" | Out-Null
Say "Da cho chay thu mot luot. Xem log: `$env:LOCALAPPDATA\storechecking-keepalive.log"
