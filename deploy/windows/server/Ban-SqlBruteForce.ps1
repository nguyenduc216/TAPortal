# T.A server hardening (operator 2026-12-02): block IPs guessing SQL Server passwords, and lock Dev_User after 5 wrong
# passwords. Runs every 2 minutes as SYSTEM (scheduled task TA-SQL-BruteForce-Ban). State and log in this folder.
#   - An address with 10 or more failed SQL logins in 10 minutes is blocked on every port (firewall rule TA-Ban-SQL-BruteForce)
#     for 7 days. Never blocked: this machine and the office network 192.168.1.0/24.
#   - Dev_User: 5 wrong passwords within 30 minutes -> the login is disabled for 30 minutes, then enabled again.
#   - Operator 2026-12-02: an address trying 'sa' (disabled) or a login that does not exist on this server is blocked at the
#     first try (real users only use the enabled logins; Dev_User is never counted here, even while it is locked).
# Unblock an address:  powershell -File Ban-SqlBruteForce.ps1 -Unban 1.2.3.4
# Unlock Dev_User now: powershell -File Ban-SqlBruteForce.ps1 -UnlockDevUser
param([string]$Unban, [switch]$UnlockDevUser)
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$statePath = Join-Path $dir 'ban-state.json'
$logPath = Join-Path $dir 'ban.log'
$rule = 'TA-Ban-SQL-BruteForce'
$instance = '.\MSSQLSERVER2014'
$provider = 'MSSQL$MSSQLSERVER2014'
$banThreshold = 10; $banWindowMin = 10; $banDays = 7
$devLogin = 'Dev_User'; $devThreshold = 5; $devWindowMin = 30; $devLockMin = 30

function Log($text) { Add-Content -Path $logPath -Value ("{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $text) -Encoding UTF8 }
function Safe($ip) {
  if ($ip -in @('127.0.0.1', '::1', '<local machine>')) { return $true }
  if ($ip -like '192.168.1.*') { return $true }
  return $false
}
function Sql($query) { & sqlcmd -S $instance -E -b -Q $query 2>&1 | Out-String }

$state = @{ bans = @{}; devLockedAt = $null; devUnlockedAt = $null }
if (Test-Path $statePath) {
  $raw = Get-Content $statePath -Raw | ConvertFrom-Json
  foreach ($p in $raw.bans.PSObject.Properties) { $state.bans[$p.Name] = [datetime]$p.Value }
  if ($raw.devLockedAt) { $state.devLockedAt = [datetime]$raw.devLockedAt }
  if ($raw.devUnlockedAt) { $state.devUnlockedAt = [datetime]$raw.devUnlockedAt }
}
$now = Get-Date

function ApplyRule {
  $ips = @($state.bans.Keys | Sort-Object)
  $existing = Get-NetFirewallRule -Name $rule -ErrorAction SilentlyContinue
  if ($ips.Count -eq 0) { if ($existing) { Remove-NetFirewallRule -Name $rule }; return }
  if ($existing) { Set-NetFirewallRule -Name $rule -RemoteAddress $ips -Enabled True }
  else { New-NetFirewallRule -Name $rule -DisplayName $rule -Group 'TA-Hardening-20261202' -Direction Inbound -Action Block -Profile Any -RemoteAddress $ips | Out-Null }
}
function Save {
  $out = @{ bans = @{}; devLockedAt = $state.devLockedAt; devUnlockedAt = $state.devUnlockedAt }
  foreach ($k in $state.bans.Keys) { $out.bans[$k] = $state.bans[$k].ToString('o') }
  $out | ConvertTo-Json -Depth 4 | Set-Content -Path $statePath -Encoding UTF8
}

if ($Unban) { $state.bans.Remove($Unban); ApplyRule; Save; Log "UNBAN $Unban (manual)"; "Unbanned $Unban"; return }
if ($UnlockDevUser) { Sql "ALTER LOGIN [$devLogin] ENABLE" | Out-Null; $state.devLockedAt = $null; $state.devUnlockedAt = $now; Save; Log "UNLOCK $devLogin (manual)"; "Unlocked $devLogin"; return }

# Failed SQL logins (18456 wrong login/password, 18470 disabled login) in the longest window needed.
$since = $now.AddMinutes(-[Math]::Max($banWindowMin, $devWindowMin))
$events = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = $provider; Id = 18456, 18470; StartTime = $since } -ErrorAction SilentlyContinue
$fails = foreach ($e in $events) {
  $m = $e.Message
  $ip = if ($m -match 'CLIENT: ([^\]]+)\]') { $matches[1].Trim() } else { '' }
  $user = if ($m -match "user '([^']*)'") { $matches[1] } else { '' }
  [pscustomobject]@{ At = $e.TimeCreated; Ip = $ip; User = $user }
}

# 1. Block guessing addresses.
$changed = $false
# Logins in use: enabled SQL logins (Dev_User always, so its own lock never bans the operator).
$known = @(& sqlcmd -S $instance -E -h -1 -W -Q "SET NOCOUNT ON; SELECT name FROM sys.server_principals WHERE type='S' AND is_disabled=0" 2>$null | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($known.Count -gt 0) {
  $known += $devLogin
  $fails | Where-Object { $_.At -ge $now.AddMinutes(-$banWindowMin) -and $_.Ip -and $_.User -and -not (Safe $_.Ip) -and -not ($known -contains $_.User) } | Group-Object Ip | ForEach-Object {
    if (-not $state.bans.ContainsKey($_.Name)) {
      $state.bans[$_.Name] = $now; $changed = $true
      Log ("BAN {0} (tried unknown/disabled login: {1})" -f $_.Name, (($_.Group.User | Sort-Object -Unique) -join ','))
    }
  }
}
$fails | Where-Object { $_.At -ge $now.AddMinutes(-$banWindowMin) -and $_.Ip -and -not (Safe $_.Ip) } | Group-Object Ip | Where-Object { $_.Count -ge $banThreshold } | ForEach-Object {
  if (-not $state.bans.ContainsKey($_.Name)) {
    $state.bans[$_.Name] = $now; $changed = $true
    Log ("BAN {0} ({1} failed SQL logins in {2} min, users: {3})" -f $_.Name, $_.Count, $banWindowMin, (($_.Group.User | Sort-Object -Unique) -join ','))
  }
}
foreach ($ip in @($state.bans.Keys)) {
  if ($state.bans[$ip] -lt $now.AddDays(-$banDays)) { $state.bans.Remove($ip); $changed = $true; Log "UNBAN $ip (after $banDays days)" }
}
if ($changed) { ApplyRule }

# 2. Dev_User: 5 wrong passwords in 30 minutes -> disabled for 30 minutes.
if ($state.devLockedAt) {
  if ($state.devLockedAt -lt $now.AddMinutes(-$devLockMin)) {
    Sql "ALTER LOGIN [$devLogin] ENABLE" | Out-Null
    $state.devLockedAt = $null; $state.devUnlockedAt = $now
    Log "UNLOCK $devLogin (after $devLockMin min)"
  }
} else {
  $from = $now.AddMinutes(-$devWindowMin)
  if ($state.devUnlockedAt -and $state.devUnlockedAt -gt $from) { $from = $state.devUnlockedAt }
  $devFails = @($fails | Where-Object { $_.User -eq $devLogin -and $_.At -ge $from })
  if ($devFails.Count -ge $devThreshold) {
    Sql "ALTER LOGIN [$devLogin] DISABLE" | Out-Null
    $state.devLockedAt = $now
    Log ("LOCK {0} ({1} wrong passwords since {2:HH:mm}, from {3})" -f $devLogin, $devFails.Count, $from, (($devFails.Ip | Sort-Object -Unique) -join ','))
  }
}
Save
