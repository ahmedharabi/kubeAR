# Demo: deploys nginx, keeps it for a while, then deletes it - watch the pod appear and disappear in the app.
# Needs the tunnel + backend from start-all.ps1 to be running.
#
#   powershell -ExecutionPolicy Bypass -File Tools\demo-nginx.ps1                  # 1 pod for 60 s
#   powershell -ExecutionPolicy Bypass -File Tools\demo-nginx.ps1 -Replicas 3 -Seconds 90
#
# Ctrl+C during the wait still deletes the deployment.

param(
    [int]$Seconds = 60,
    [ValidateRange(1, 10)][int]$Replicas = 1,
    [string]$Name = "nginx"
)

$ErrorActionPreference = "Continue"   # native stderr must not abort (PS 5.1); exit codes are checked
$projectRoot = Split-Path -Parent $PSScriptRoot
$kubeconfig  = Join-Path (Split-Path -Parent $projectRoot) "kubecore-tunnel.yaml"

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }
function Kube { & kubectl --kubeconfig $kubeconfig -n default @args }

if (-not (Test-Path $kubeconfig)) { Fail "Missing: $kubeconfig" }
Kube get --raw /readyz 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) { Fail "Kubernetes API not reachable - run start-all.ps1 first (is the tunnel window open?)" }

Kube get deployment $Name 2>$null | Out-Null
if ($LASTEXITCODE -eq 0) {
    Write-Host "Deployment '$Name' already exists - removing the old one first."
    Kube delete deployment $Name --wait=true | Out-Null
}

Step "Deploying $Name ($Replicas replica(s))"
Kube create deployment $Name --image=nginx --replicas=$Replicas
if ($LASTEXITCODE -ne 0) { Fail "kubectl create failed" }
try {
    Kube rollout status deployment/$Name --timeout=120s
    Kube get pods -l app=$Name -o wide
    Write-Host "`nThe pod(s) should now appear in the app (within 5 s)." -ForegroundColor Green

    Step "Keeping it for $Seconds s"
    for ($left = $Seconds; $left -gt 0; $left--) {
        Write-Host -NoNewline "`r  deleting in $left s   "
        Start-Sleep -Seconds 1
    }
    Write-Host ""
}
finally {
    Step "Deleting $Name"
    Kube delete deployment $Name --ignore-not-found
    Kube wait --for=delete pod -l app=$Name --timeout=60s 2>$null | Out-Null
    Kube get pods
    Write-Host "`nDone - the pod(s) should disappear from the app." -ForegroundColor Green
}
