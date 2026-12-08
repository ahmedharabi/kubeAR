# K8s AR Explorer

Desktop augmented-reality viewer for a live Kubernetes cluster (Unity 6, Windows).
Nodes appear as server racks, pods as small containers hovering above their node, connected by animated lines.
The view polls the Express backend every 5 s and applies **differential updates**: only changed resources are created, removed or modified.
A webcam mode recognises printed cards (Kubernetes / Node / Pod) and places the matching visualisation on the card.

![System overview](docs/images/system-overview.webp)

## Screenshots

![Three cards, three views](docs/images/card-views.webp)

| Status colours (mock backend: pending pod in yellow) | Node failure (mock backend: worker2 NotReady in red) |
|---|---|
| ![Status colours](docs/images/mock-status-colours.png) | ![Node NotReady](docs/images/mock-node-notready.png) |

Green = Ready / Running, yellow = Pending, red = Failed / NotReady, grey = Unknown.

---

## 1. Requirements

| What | Version / note |
|---|---|
| Unity Editor | **6000.3.30f1** (Unity 6), with *Windows Build Support (Mono)* (installed here) |
| Node.js | any LTS (for the Express backend / mock backend) |
| Kubernetes cluster | reachable by your Express backend (kubeconfig) |
| Webcam | any webcam that Windows supports (only for AR mode) |
| Printer | for the cards (`Assets/Cards/PrintSheet_A4_300dpi.png`) |

The project has no paid or third-party Unity packages. It uses Unity's built-in TextMeshPro, Input System, UnityWebRequest and LineRenderer.

## 2. Start the backend

**Real cluster (your Express server, unchanged):**
```powershell
cd <your-backend-folder>
node server.js        # or: npm start  -> http://localhost:3000/api/cluster
```
Check it: `curl http://localhost:3000/api/cluster`.

**No cluster? Use the mock backend** (same JSON format, changes every 7 s: pods are created and deleted, change status, move to another node, and a node goes NotReady):
```powershell
cd Tools\mock-backend
node server.js                 # port 3000; PORT=3001 to change
```
To simulate an outage, open `http://localhost:3000/mock/outage?on=1` (and `?on=0` to end it). `/mock/static?on=1` freezes the data.
Only run one of the two servers, since both use port 3000.

## 2b. Restarting everything (real cluster on AWS)

1. Start the **EC2 instance** in the AWS console and copy its current *Public IPv4 DNS* (it changes after a stop/start).
2. Run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\start-all.ps1 -Ec2Host <public-dns>
   ```
   The script starts the cluster VMs (`cp1`, `worker1`, `worker2`, which don't autostart), opens the SSH tunnel and the backend in their own windows, waits until the API and backend answer, and launches the app. Use `-NoApp` to run the app from the Unity Editor instead. The EC2 address is remembered in `Tools/.ec2host` (local only, never committed), so `-Ec2Host` is only needed the first time or when the address changes.
3. To stop: close the app, then the *K8s AR backend* and *K8s tunnel* windows. Stop the EC2 instance in the console if you don't want it billed.

Requirements: Node >= 22.19, key `~/.ssh/aws-k8s` authorised on the EC2 host, `../kubecore-tunnel.yaml` (kubeconfig with server `https://127.0.0.1:6443`; contains credentials, never commit it).

### Live demo scripts

Run these while the app is open (after `start-all.ps1`) to show live updates. Both clean up even if stopped with Ctrl+C.

```powershell
powershell -ExecutionPolicy Bypass -File Tools\demo-nginx.ps1
```
Deploys `nginx` in the `default` namespace, keeps it 60 s, then deletes it: the pod appears in the app, then disappears. Options: `-Seconds 90`, `-Replicas 3`.

```powershell
powershell -ExecutionPolicy Bypass -File Tools\demo-node-outage.ps1 -Ec2Host <public-dns>
```
Pauses the `worker1` VM for 75 s, then resumes it: the rack turns red (NotReady) after ~40-50 s and green again shortly after the resume. Options: `-Node worker2`, `-Seconds 90` (keep it above ~60 s: Kubernetes waits ~40 s before marking a node NotReady). `cp1` is not allowed, since pausing it takes the whole API down.

## 3. Run in Unity

1. Open the project in Unity Hub (`k8s-ar` folder, Unity 6000.3.30f1).
2. Open **Assets/Scenes/MainScene.unity**.
3. Press **Play**.

The API URL is set on **App → ClusterManager → Api Url** (default `http://localhost:3000/api/cluster`).

Optional: **K8s AR → Setup Project** regenerates the scene, materials, prefabs and card images, and re-applies the required settings (HTTP allowed for localhost, scene in Build Settings).

### Controls
| Input | Action |
|---|---|
| Drag mouse | orbit camera (auto-rotates when idle) |
| Scroll | zoom |
| Hover | detail tooltip for a node/pod |
| `1` / `2` / `3` | cluster overview / nodes view / pods view |
| `Tab` (or `A`) | toggle **AR webcam mode** |
| `C` | next webcam (AR) |
| `R` | reset camera · `H` toggle help · `Esc` leave AR / quit |
| `M` | mute / unmute sound effects (start muted with `-k8sMute`) |

### Sound effects

All sounds are generated in code (`Assets/Scripts/Audio/SfxSynth.cs`), with no audio files and no third-party assets. `SoundManager` creates itself when the scene loads, so no scene setup is needed. A cluster update plays at most one sound, chosen by priority.

| Sound | When |
|---|---|
| Click | clicking a node or pod |
| ViewSwitch | switching cluster / nodes / pods view |
| AROn / AROff | entering / leaving webcam AR mode |
| CardFound / CardLost | a card is recognised / leaves the image |
| PodAdded / PodRemoved | a pod (or node) appears / disappears |
| Warning | a node goes NotReady or a pod Failed |
| Recovered | a node or pod becomes healthy again |
| Online / Offline | the backend connection comes up / goes down |

Listen to them outside the app in `Builds/SFX/*.wav` (regenerate with **K8s AR → Export Sound Effects (WAV)**).

## 4. Windows build

Use **K8s AR → Build Windows (x64)** (output `Builds/Windows/K8sARExplorer.exe`), or from a terminal (with the Editor closed):
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod K8sAR.EditorTools.BuildScript.BuildWindows -logFile build.log
```
Command-line options for the exe: `-apiUrl http://host:3000/api/cluster`, `-webcam "Camera name"`.

## 5. AR cards

1. Print `Assets/Cards/PrintSheet_A4_300dpi.png` at **100 % / actual size** (no "fit to page"). The black frames are then 8 cm wide.
   If you print at another size, set **AR → ImageTracker → Card Size Meters** to the measured frame width.
2. Cut out the cards and keep the white border around the black frame.
3. In the app press `Tab`, then hold a card in front of the webcam:
   * **Kubernetes card** → full cluster on the card
   * **Node card** → nodes only: every rack side by side with its status, CPU, memory and pod count
   * **Pod card** → pods only: enlarged pods, one row per node (unscheduled pods in the last row)
4. The cluster follows the card's position and tilt.

Tips: use even lighting and avoid glare on glossy paper. The card should cover at least 1/8 of the image width. The HUD shows the match score and processing time.

## 6. Automated tests

129 EditMode tests (Window → General → Test Runner → EditMode → Run All), or headless with the Editor closed:
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml -logFile tests.log
```
They cover:
* **JSON**: parsing the backend format, UID/name identity, invalid payloads (HTML, `{}`, error objects) and duplicates.
* **Diff/sync**: create, delete, status/IP change, reassignment, UID replacement; failures keep the last valid state; recovery after an outage.
* **HTTP**: the real `ClusterApi` against an in-process HTTP server, including 500 errors, malformed bodies, timeouts and an unreachable host.
* **Renderer**: objects/connections created, updated in place (same instance), removed; reassignment rewires the line; orphan pods; view modes; 150-pod cluster.
* **Card detector**: synthetic camera frames at all rotations, under perspective, with small cards, clutter and noise, two cards at once, a frame without art; pose recovery (< 1.2 cm, < 4°); speed (~4 ms per frame).
* **Scene**: every reference in MainScene is wired, prefabs are complete, materials have valid shaders, HTTP is allowed, the scene is in the build.

## 7. Architecture

![Module architecture](docs/images/module-architecture.webp)

![AR card recognition](docs/images/ar-card-pipeline.webp)

The diagrams are generated by code: `python Tools/docs/make_diagrams.py` rebuilds the diagrams in `docs/images/` (needs `pip install playwright pillow` and `python -m playwright install chromium`; the Poppins font is bundled in `Tools/docs/fonts`).

### Code layout

```
Assets/Scripts/
  Models/        ClusterData.cs (JSON model + parsing), HealthState.cs (status -> colour)
  API/           ClusterApi.cs (UnityWebRequest, IClusterDataSource)
  Managers/      ClusterManager.cs (5 s polling, error handling)
                 ClusterDiff.cs (ClusterState, ClusterDiff, ClusterSync: pure, unit-tested)
                 VisualizationManager.cs (input, view modes, AR card -> view)
                 HudOverlay.cs (status, counts, change log, tooltip)
  Visualization/ ClusterRenderer.cs (applies diffs, layout, visibility)
                 NodeRenderer.cs / PodRenderer.cs / ResourceView.cs (animation, status colour)
                 ConnectionRenderer.cs (Bezier LineRenderer pod -> node)
                 ClusterLayout.cs (grid, pod rings, nodes/pods views), VisualFactory.cs (procedural models)
                 VisualTheme.cs, CameraRig.cs, Billboard.cs
  AR/            WebcamManager.cs, ImageTracker.cs, CardDetector.cs, Homography.cs,
                 CardArt.cs (card geometry + artwork), ARModeController.cs
  Audio/         SfxSynth.cs (procedural sounds), SoundRules.cs (event -> sound),
                 SoundManager.cs (self-creating player, M = mute)
  Editor/        ProjectSetup.cs (generates scene/assets/settings), BuildScript.cs, SfxExport.cs
Assets/Tests/EditMode/   129 tests
Assets/Prefabs/          Node.prefab, Pod.prefab (generated; editable)
Assets/Cards/            card PNGs + A4 print sheet
Tools/mock-backend/      dependency-free mock of /api/cluster
Tools/docs/              make_diagrams.py (README diagrams)
docs/images/             diagrams + screenshots
```

**Identity**: a resource is keyed by its Kubernetes `uid` when the backend sends one. Otherwise nodes use their name and pods use `namespace/name`.
Your backend currently sends no UIDs, so name-based identity is used. To switch to real UIDs, you can add one optional field per object in the backend's mapping (no other change needed):
```js
uid: node.metadata.uid,     // in the nodes map
uid: pod.metadata.uid,      // in the pods map (optionally also: namespace: pod.metadata.namespace)
```

## 8. Why this AR approach

| Option | Windows desktop + webcam? | Verdict |
|---|---|---|
| AR Foundation | No: providers are ARCore, ARKit, visionOS, OpenXR/HoloLens; no webcam provider | not usable |
| Vuforia Engine | Windows only as **UWP** apps (HoloLens / UWP), not standard Windows builds; needs a license key, watermark on free tier | not usable for our Windows build |
| OpenCV for Unity (Enox) | yes | paid asset |
| OpenCvSharp | yes, but native DLL bundling, NuGet packages, manual Unity integration | possible, heavy |
| **Own C# marker detector** (chosen) | yes, pure C#, runs in Editor and Windows build | free, no dependencies, unit-tested |

The detector finds the card's black frame with an adaptive threshold, connected components and a quad fit. It rectifies the inside with a homography and identifies the artwork by normalised cross-correlation against the card images. The same homography gives the card's 3D pose, so this is real marker-based tracking, not just image classification.

## 9. Known limitations

* **Cards need the black frame.** Arbitrary images or logos without a frame are not recognised, because natural-feature tracking would need OpenCV-class feature matching. You can change the art inside a card (e.g. the official Kubernetes logo). Edit `Assets/Cards/Card_*.png` *inside the white area only*, keep the frame and the top-left square, and keep the texture readable.
* **Pose accuracy depends on the assumed webcam FOV** (`ImageTracker → Webcam Horizontal Fov`, default 60°). If the cluster seems to float or drift, adjust it (typical laptop webcams: 55–75°).
* Fast motion, motion blur, strong glare or a card that covers less than ~45 px may drop tracking. The view hides after 0.5 s without detection.
* Only one visualisation is shown at a time (the best-matching card wins).
* Pods come only from the `default` namespace, because that is what the backend returns.
* Polling interval is 5 s, so changes appear up to ~5 s after they happen in the cluster.
* Pods reference nodes by name; a pod whose node is unknown waits in a row in front of the cluster (no connection).
* Built-in Render Pipeline (the project's current setting). No bloom post-processing.
