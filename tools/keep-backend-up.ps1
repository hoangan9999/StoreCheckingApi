#Requires -Version 5.1
<#
.SYNOPSIS
    Make sure the backend is running. Meant to be run by a scheduled task, not by hand.

.DESCRIPTION
    The rule this enforces is simple: if the machine is on, the API answers.

    Docker Desktop's own "start when you sign in" covers a reboot, but not the case that
    actually happened three times in one afternoon — Docker Desktop stopping while the
    machine stayed on. Nothing brings it back on its own, and the app on the phone is dead
    until somebody notices. This checks, and fixes it.

    Everything here is safe to repeat. `docker compose up -d` starts what is missing and
    leaves what is already running alone, so a run when all is well does nothing at all.

.PARAMETER Quiet
    Only write a log line when something was actually wrong. What the scheduled task uses:
    a line every five minutes saying "fine" would bury the ones worth reading.
#>
[CmdletBinding()]
param(
    [int]   $DockerWaitSeconds = 180,
    [string]$LogPath           = "$env:LOCALAPPDATA\storechecking-keepalive.log",
    [switch]$Quiet,

    # Kiểm mãi thay vì kiểm một lần rồi thoát. Dùng cho lối tắt trong thư mục Startup —
    # tác vụ theo lịch của Windows thì gọn hơn nhưng đăng ký nó cần quyền quản trị.
    [switch]$Loop,
    [int]   $IntervalMinutes = 5
)

# 'Continue', KHÔNG phải 'Stop'. PowerShell 5.1 bọc mỗi dòng stderr của chương trình ngoài
# thành một bản ghi lỗi; với 'Stop' thì dòng tiến trình bình thường của docker compose —
# "Container storechecking-db  Running" — trở thành lỗi kết thúc và giết cả lượt kiểm.
# Đã xảy ra thật ngay lượt đầu. Ở đây chỉ tin vào $LASTEXITCODE.
$ErrorActionPreference = 'Continue'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }

$root = Split-Path -Parent $PSScriptRoot

# Python của máy đọc tiếng Anh. Môi trường riêng chứ không phải Python hệ thống: cài
# kokoro-onnx vào Python hệ thống đã hỏng thật ở đây (không thay nổi f2py.exe của numpy
# nếu không có quyền quản trị).
$script:VoicePython = $env:KOKORO_PYTHON
if (-not $script:VoicePython) { $script:VoicePython = 'C:\Packing\tts\Scripts\python.exe' }

function Write-Line([string]$text, [switch]$Always) {
    $line = "{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $text
    if ($Always -or -not $Quiet) { Write-Host $line }
    try {
        # Keep the log from growing forever — nobody prunes a file they never look at.
        if ((Test-Path $LogPath) -and (Get-Item $LogPath).Length -gt 512KB) {
            $keep = Get-Content $LogPath -Tail 200
            Set-Content $LogPath $keep -Encoding utf8
        }
        Add-Content -Path $LogPath -Value $line -Encoding utf8
    } catch { }
}

function Test-Docker {
    # Không chuyển hướng stderr: xem chú thích về ErrorActionPreference ở đầu file.
    & docker version --format '{{.Server.Version}}' | Out-Null
    return $LASTEXITCODE -eq 0
}

function Invoke-DailyBackup {
    # Chạy sau 01:00 và chỉ một lượt mỗi ngày, dựa vào một file mốc ghi ngày đã chạy.
    #
    # Chính file mốc đó là cơ chế bù: máy tắt cả đêm thì sáng bật lên, ngày ghi trong mốc
    # vẫn là hôm qua nên lượt sao lưu chạy ngay. Lịch chạy đặt ở NAS không làm được điều
    # này — nó không bật hộ được cái PC đang tắt, và đêm đó mất luôn.
    $marker = "$env:LOCALAPPDATA\storechecking-backup.lastrun"
    $today  = Get-Date -Format 'yyyy-MM-dd'

    if ((Get-Date).Hour -lt 1) { return }
    if ((Test-Path $marker) -and ((Get-Content $marker -Raw).Trim() -eq $today)) { return }

    Write-Line "Chạy sao lưu database hằng ngày." -Always
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'backup-to-nas.ps1') | Out-Null

    if ($LASTEXITCODE -eq 0) {
        # Chỉ đánh dấu khi ĐÃ xong. Hỏng mà vẫn đánh dấu thì hôm đó coi như mất bản sao lưu
        # và không ai biết.
        Set-Content $marker $today -Encoding ascii
        Write-Line "Sao lưu xong." -Always
    } else {
        Write-Line "Sao lưu chưa xong, lượt sau thử lại." -Always
    }
}

function Stop-StaleVoice {
    # /health im ma tien trinh con song nghia la TREO, khong phai da chet - va mot may doc
    # treo van GIU cong 5055, nen may doc moi khong bind duoc roi chet ngay, de lai dung
    # cai treo cu. Vong canh se bat lai mai ma khong bao gio doc duoc cau nao.
    #
    # Khong phai lo xa: Event log cua may nay ghi 2026-12-09 17:47:57 "Application Hang -
    # The program python.exe version 3.12... stopped interacting with Windows and was
    # closed", dung luc ca may doc va vong canh cu bien mat.
    #
    # Khop theo DONG LENH, dung tat moi python.exe. May nay con giong Adam (mot server.py
    # khac, cong 5050) dang chay, tat no la hong phan video marketing. Khop
    # kokoro-server.py bat dung CA HAI tien trinh cua may doc - shim cua venv va tien
    # trinh con that - vi dong lenh cua ca hai deu co ten file do.
    $stale = @(Get-CimInstance Win32_Process -Filter "Name='python.exe'" -ErrorAction SilentlyContinue |
                Where-Object { $_.CommandLine -and $_.CommandLine -like '*kokoro-server.py*' })
    if (-not $stale) { return }

    Write-Line ("May doc treo chu khong chet ({0} tien trinh) - tat han truoc khi bat lai." -f $stale.Count) -Always
    foreach ($p in $stale) {
        try { Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop }
        catch { Write-Line ("Khong tat duoc PID {0}: {1}" -f $p.ProcessId, $_.Exception.Message) -Always }
    }
    Start-Sleep -Seconds 2   # cho Windows tha cong 5055, khong thi bind van truot
}

function Invoke-VoiceCheck {
    # Máy đọc tiếng Anh (Kokoro) chạy NGOÀI Docker, vì model phải nạp một lần rồi giữ và
    # ONNX Runtime không có chỗ nào chạy được trong ảnh API.
    #
    # Gộp vào lượt canh này thay vì thêm một lối tắt Startup thứ hai: cùng một luật
    # "máy bật thì nó trả lời", mà một lối tắt nữa là một thứ nữa để quên cài trên máy sau.
    #
    # ⚠️ Hỏng ở đây KHÔNG được chạm tới phần container. App còn giọng của máy để lùi về,
    # nên không đọc được là chuyện nhỏ; API chết là cả app chết.
    if (-not (Test-Path $script:VoicePython)) {
        Write-Line "Chưa có môi trường Python cho máy đọc ($script:VoicePython). Bỏ qua."
        return
    }

    # Hỏi chính /health thay vì tìm tiến trình python: một tiến trình còn sống mà model
    # chưa nạp xong thì chưa đọc được, và "có tiến trình" sẽ gọi đó là bình thường.
    try {
        $r = Invoke-WebRequest -Uri 'http://127.0.0.1:5055/health' -TimeoutSec 5 -UseBasicParsing
        if ($r.StatusCode -eq 200) { Write-Line "Máy đọc đang chạy."; return }
    } catch { }

    Write-Line "Máy đọc không trả lời — đang bật lại." -Always
    Stop-StaleVoice
    $log = "$env:LOCALAPPDATA\storechecking-kokoro.log"
    try {
        # -WindowStyle Hidden: lượt canh chạy ngầm, một cửa sổ console bật lên mỗi lần là
        # thứ sẽ bị tắt đi bằng tay rồi không ai hiểu vì sao giọng đọc tắt theo.
        Start-Process -FilePath $script:VoicePython `
            -ArgumentList (Join-Path $PSScriptRoot 'kokoro-server.py') `
            -WorkingDirectory $root -WindowStyle Hidden `
            -RedirectStandardOutput $log -RedirectStandardError "${log}.err"
    } catch {
        Write-Line "Bật máy đọc hỏng: $($_.Exception.Message)" -Always
        return
    }

    # Phai HOI LAI moi dam noi la da bat. Start-Process thanh cong chi nghia la tien trinh
    # da sinh ra, khong nghia la no bind duoc cong hay nap noi model - mot dong "Da bat may
    # doc" trong khi no vua chet la dong log te nhat co the, vi no lam nguoi doc tin rang
    # cho hong nam o noi khac. Cung luat voi "xoa roi phai doc lai danh sach moi dam noi da
    # xoa" ben app.
    for ($i = 1; $i -le 20; $i++) {
        Start-Sleep -Seconds 1
        try {
            $r = Invoke-WebRequest -Uri 'http://127.0.0.1:5055/health' -TimeoutSec 3 -UseBasicParsing
            if ($r.StatusCode -eq 200) { Write-Line ("Da bat may doc, len sau {0}s. Log: $log" -f $i) -Always; return }
        } catch { }
    }
    Write-Line "Bat roi ma may doc van khong tra loi sau 20s. Xem $log va ${log}.err" -Always
}

function Invoke-Check {

# Two runs at once would fight over the same containers.
$lock = Join-Path $env:TEMP 'storechecking-keepalive.lock'
$mine = $false
try {
    try {
        [IO.File]::Open($lock, 'CreateNew', 'Write', 'None').Close()
        $mine = $true
    } catch {
        Write-Line "Đang có lượt kiểm khác chạy, bỏ qua lượt này."
        return
    }

    if (-not (Test-Path (Join-Path $root '.env'))) {
        Write-Line "Chưa có .env nên chưa dựng được gì. Bỏ qua." -Always
        return
    }

    # ---------- Docker engine ----------
    if (-not (Test-Docker)) {
        Write-Line "Docker không trả lời — đang bật Docker Desktop." -Always

        $exe = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
        if (-not (Test-Path $exe)) { Write-Line "Không thấy Docker Desktop ở $exe." -Always; return }
        if (-not (Get-Process 'Docker Desktop' -ErrorAction SilentlyContinue)) { Start-Process $exe }

        $deadline = (Get-Date).AddSeconds($DockerWaitSeconds)
        while (-not (Test-Docker) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 5 }

        if (-not (Test-Docker)) {
            Write-Line "Docker vẫn chưa lên sau $DockerWaitSeconds giây. Sẽ thử lại ở lượt sau." -Always
            return
        }
        Write-Line "Docker đã lên." -Always
    }

    # ---------- Containers ----------
    # Compare against what SHOULD run rather than counting: a container can be present and
    # stopped, and a count would call that fine.
    Push-Location $root
    try {
        $running = (& docker compose ps --services --filter status=running) -split "`r?`n" | Where-Object { $_ }
        $wanted  = (& docker compose config --services) -split "`r?`n" | Where-Object { $_ }
        $missing = $wanted | Where-Object { $running -notcontains $_ }

        if (-not $missing) { Write-Line "Mọi thứ đang chạy."; return }

        Write-Line ("Chưa chạy: {0} — đang dựng lại." -f ($missing -join ', ')) -Always
        & docker compose up -d | Out-Null

        if ($LASTEXITCODE -eq 0) { Write-Line "Đã dựng lại xong." -Always }
        else { Write-Line "Dựng lại hỏng (mã $LASTEXITCODE). Xem: docker compose logs" -Always }
    }
    finally { Pop-Location }
}
finally {
    if ($mine) { Remove-Item $lock -ErrorAction SilentlyContinue }
}

}

if ($Loop) {
    Write-Line "Bắt đầu canh, mỗi $IntervalMinutes phút một lượt." -Always
    while ($true) {
        # Một lượt hỏng không được phép giết vòng canh — hỏng thì lượt sau kiểm lại.
        try { Invoke-Check } catch { Write-Line "Lượt kiểm hỏng: $($_.Exception.Message)" -Always }
        try { Invoke-VoiceCheck } catch { Write-Line "Kiểm máy đọc hỏng: $($_.Exception.Message)" -Always }
        try { Invoke-DailyBackup } catch { Write-Line "Sao lưu hỏng: $($_.Exception.Message)" -Always }
        Start-Sleep -Seconds ($IntervalMinutes * 60)
    }
} else {
    Invoke-Check
    Invoke-VoiceCheck
    Invoke-DailyBackup
}
