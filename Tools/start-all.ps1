# Starts everything K8s AR Explorer needs, in order:
#   1. cluster VMs on the EC2 host (cp1, worker1, worker2) if they are not running
#   2. SSH tunnel  localhost:6443 -> cluster API          (own window, keep it open)
#   3. Express backend on http://localhost:3000            (own window, keep it open)
#   4. the K8s AR Explorer app
#
# Run (the EC2 instance must be running; take its current Public IPv4 DNS from the EC2 console):
#   powershell -ExecutionPolicy Bypass -File Tools\start-all.ps1 -Ec2Host <public-dns-or-ip>
# Add -NoApp to start only tunnel + backend (e.g. to press Play in the Unity Editor instead).

param(
    [string]$Ec2Host = "",
    [string]$Ec2User = "ubuntu",
    [string]$SshKey = "$HOME\.ssh\aws-k8s",
    [switch]$NoApp
)

# The EC2 address is kept in Tools\.ec2host (local only, not committed): pass -Ec2Host once, it is remembered.
$hostFile = Join-Path $PSScriptRoot ".ec2host"
if ($Ec2Host) { Set-Content -Path $hostFile -Value $Ec2Host -Encoding ascii }
elseif (Test-Path $hostFile) { $Ec2Host = (Get-Content $hostFile -TotalCount 1).Trim() }
if (-not $Ec2Host) { Write-Host "ERROR: pass -Ec2Host <public DNS or IP of the EC2 instance> (remembered for next time)" -ForegroundColor Red; exit 1 }

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot            # ...\k8s-ar
$arRoot      = Split-Path -Parent $projectRoot             # ...\ar-project
$kubeconfig  = Join-Path $arRoot "kubecore-tunnel.yaml"
$backendDir  = Join-Path $arRoot "k8s-api-main"
$appExe      = Join-Path $projectRoot "Builds\Windows\K8sARExplorer.exe"
$sshArgs     = @("-i", $SshKey, "-o", "ConnectTimeout=15", "$Ec2User@$Ec2Host")

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }
function Wait-Until([scriptblock]$test, [int]$seconds, [string]$what) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) { if (& $test) { return $true }; Start-Sleep -Seconds 2 }
    Fail "$what did not become ready within $seconds s"
}
function Test-Port($port) {
    try { $c = New-Object Net.Sockets.TcpClient; $c.Connect("127.0.0.1", $port); $c.Close(); $true } catch { $false }
}

foreach ($p in @($SshKey, $kubeconfig, $backendDir, (Join-Path $backendDir "node_modules"))) {
    if (-not (Test-Path $p)) { Fail "Missing: $p" }
}
$nodeVersion = [version]((node --version).TrimStart("v"))
if ($nodeVersion -lt [version]"22.19.0") { Fail "Node $nodeVersion is too old for @kubernetes/client-node 2.x (need >= 22.19)" }

Step "1/4 Cluster VMs on $Ec2Host"
& ssh @sshArgs 'for d in cp1 worker1 worker2; do if [ "$(virsh domstate $d)" != "running" ]; then virsh start $d >/dev/null && echo "started $d"; else echo "$d already running"; fi; done'
if ($LASTEXITCODE -ne 0) { Fail "SSH to $Ec2Host failed (instance stopped? new public address? security group?)" }

Step "2/4 SSH tunnel localhost:6443 -> 192.168.50.10:6443"
if (Test-Port 6443) {
    Write-Host "Port 6443 already open - assuming the tunnel is running."
} else {
    Start-Process powershell -ArgumentList @("-NoExit", "-Command",
        "`$host.UI.RawUI.WindowTitle = 'K8s tunnel (keep open)'; ssh -i '$SshKey' -N -o ServerAliveInterval=30 -o ExitOnForwardFailure=yes -L 6443:192.168.50.10:6443 $Ec2User@$Ec2Host")
    Wait-Until { Test-Port 6443 } 30 "SSH tunnel" | Out-Null
}
Write-Host "Waiting for the Kubernetes API (VMs may still be booting)..."
# "Continue" locally: in Windows PowerShell 5.1 kubectl's stderr ("not ready yet") would otherwise abort the script.
Wait-Until { $ErrorActionPreference = "Continue"; [bool]((kubectl --kubeconfig $kubeconfig --request-timeout=5s get --raw /readyz 2>$null) -match "ok") } 240 "Kubernetes API" | Out-Null
kubectl --kubeconfig $kubeconfig get nodes

Step "3/4 Express backend"
$backendUp = $false
try { $backendUp = (Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 http://localhost:3000/health).StatusCode -eq 200 } catch { }
if ($backendUp) {
    Write-Host "Backend already running on port 3000."
} else {
    Start-Process powershell -WorkingDirectory $backendDir -ArgumentList @("-NoExit", "-Command",
        "`$host.UI.RawUI.WindowTitle = 'K8s AR backend (keep open)'; `$env:KUBECONFIG = '$kubeconfig'; npm start")
    Wait-Until { try { (Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 http://localhost:3000/health).StatusCode -eq 200 } catch { $false } } 60 "Backend" | Out-Null
}
$cluster = Invoke-RestMethod -TimeoutSec 20 http://localhost:3000/api/cluster
Write-Host ("Backend OK: {0} nodes, {1} pods" -f $cluster.nodes.Count, $cluster.pods.Count) -ForegroundColor Green

Step "4/4 App"
if ($NoApp) {
    Write-Host "Skipped (-NoApp). Open MainScene in Unity and press Play."
} elseif (Test-Path $appExe) {
    Start-Process $appExe -ArgumentList "-screen-fullscreen", "0", "-screen-width", "1600", "-screen-height", "900"
    Write-Host "K8s AR Explorer started. Press Tab for webcam AR mode."
} else {
    Write-Host "No build at $appExe - open MainScene in Unity and press Play (or K8s AR > Build Windows)."
}
Write-Host "`nTo stop: close the app, then the 'K8s AR backend' and 'K8s tunnel' windows." -ForegroundColor Cyan
