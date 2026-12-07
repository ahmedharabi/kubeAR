# Demo: takes a worker node down (pauses its VM), then brings it back.
# In the app the rack turns red (NotReady) after ~40-50 s, then green again after the resume.
# Needs the tunnel from start-all.ps1 and SSH access to the EC2 host.
#
#   powershell -ExecutionPolicy Bypass -File Tools\demo-node-outage.ps1 (-Ec2Host only needed the first time or when the address changes)
#   powershell -ExecutionPolicy Bypass -File Tools\demo-node-outage.ps1 -Node worker2 -Seconds 90
#
# Kubernetes needs ~40 s without heartbeats before it marks a node NotReady, so keep -Seconds above ~60.
# Only workers can be used: pausing cp1 would take the whole Kubernetes API down.
# Ctrl+C during the wait still resumes the node.

param(
    [string]$Ec2Host = "",
    [string]$Ec2User = "ubuntu",
    [string]$SshKey = "$HOME\.ssh\aws-k8s",
    [ValidateSet("worker1", "worker2")][string]$Node = "worker1",
    [ValidateRange(20, 600)][int]$Seconds = 75
)

# The EC2 address is kept in Tools\.ec2host (local only, not committed): pass -Ec2Host once, it is remembered.
$hostFile = Join-Path $PSScriptRoot ".ec2host"
if ($Ec2Host) { Set-Content -Path $hostFile -Value $Ec2Host -Encoding ascii }
elseif (Test-Path $hostFile) { $Ec2Host = (Get-Content $hostFile -TotalCount 1).Trim() }
if (-not $Ec2Host) { Write-Host "ERROR: pass -Ec2Host <public DNS or IP of the EC2 instance> (remembered for next time)" -ForegroundColor Red; exit 1 }

$ErrorActionPreference = "Continue"   # native stderr must not abort (PS 5.1); exit codes are checked
$projectRoot = Split-Path -Parent $PSScriptRoot
$kubeconfig  = Join-Path (Split-Path -Parent $projectRoot) "kubecore-tunnel.yaml"
$sshArgs     = @("-i", $SshKey, "-o", "ConnectTimeout=15", "$Ec2User@$Ec2Host")

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }
function Get-NodeStatus {
    $line = & kubectl --kubeconfig $kubeconfig --request-timeout=5s get node $Node --no-headers 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $line) { return "?" }
    return ($line -split "\s+")[1]
}

foreach ($p in @($SshKey, $kubeconfig)) { if (-not (Test-Path $p)) { Fail "Missing: $p" } }
$before = Get-NodeStatus
if ($before -eq "?") { Fail "Kubernetes API not reachable - run start-all.ps1 first (is the tunnel window open?)" }
Write-Host "$Node is $before"

Step "Taking $Node down (pausing its VM on $Ec2Host)"
& ssh @sshArgs "virsh suspend $Node >/dev/null && echo $Node is now: `$(virsh domstate $Node)"
if ($LASTEXITCODE -ne 0) { Fail "SSH/virsh failed (instance stopped? new public DNS? pass -Ec2Host)" }
$start = Get-Date
try {
    Step "Down for $Seconds s - watch the rack turn red in the app"
    $last = ""
    while (((Get-Date) - $start).TotalSeconds -lt $Seconds) {
        $status = Get-NodeStatus
        $elapsed = [int]((Get-Date) - $start).TotalSeconds
        if ($status -ne $last) {
            $color = if ($status -eq "Ready") { "Green" } else { "Red" }
            Write-Host ("`r  {0,3}s  {1} is {2}            " -f $elapsed, $Node, $status) -ForegroundColor $color
            $last = $status
        }
        Write-Host -NoNewline ("`r  {0,3}s / {1}s" -f $elapsed, $Seconds)
        Start-Sleep -Seconds 3
    }
    Write-Host ""
}
finally {
    Step "Bringing $Node back"
    & ssh @sshArgs "virsh resume $Node >/dev/null; echo $Node is now: `$(virsh domstate $Node)"
}

Write-Host "Waiting for Kubernetes to see it Ready again..."
$deadline = (Get-Date).AddSeconds(180)
while ((Get-Date) -lt $deadline) {
    if ((Get-NodeStatus) -eq "Ready") {
        Write-Host "$Node is Ready again - the rack should turn green." -ForegroundColor Green
        exit 0
    }
    Start-Sleep -Seconds 3
}
Write-Host "$Node is still not Ready after 3 min - check 'kubectl get nodes'." -ForegroundColor Yellow
exit 1
