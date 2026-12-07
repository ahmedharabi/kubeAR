using System;
using System.Collections;
using K8sAR.API;
using UnityEngine;

namespace K8sAR.Managers
{
    /// <summary>
    /// Polls the Express backend every <see cref="pollIntervalSeconds"/> and publishes differential updates.
    /// When the backend is unreachable the last valid state is kept and polling continues.
    /// </summary>
    public class ClusterManager : MonoBehaviour
    {
        [Tooltip("Express endpoint returning { nodes: [...], pods: [...] }")]
        public string apiUrl = "http://localhost:3000/api/cluster";
        [Min(1f)] public float pollIntervalSeconds = 5f;
        [Min(1)] public int requestTimeoutSeconds = 4;

        /// <summary>Raised after every successful poll that changed something (and on the first poll).</summary>
        public event Action<ClusterDiff, ClusterState> ClusterChanged;
        /// <summary>Raised after every poll, successful or not.</summary>
        public event Action<ClusterSync> SyncStatusChanged;

        public ClusterSync Sync { get; } = new ClusterSync();

        /// <summary>Replace to inject a different data source (tests, offline demo).</summary>
        public IClusterDataSource DataSource { get; set; }

        bool _firstSuccess = true;

        void Start()
        {
            // Command-line override for builds: K8sAR.exe -apiUrl http://host:3000/api/cluster
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-apiUrl") apiUrl = args[i + 1];

            if (DataSource == null) DataSource = new ClusterApi(apiUrl, requestTimeoutSeconds);
            StartCoroutine(PollLoop());
        }

        IEnumerator PollLoop()
        {
            while (true)
            {
                float started = Time.realtimeSinceStartup;
                FetchResult result = default;
                yield return DataSource.Fetch(r => result = r);
                HandleResult(result);

                float wait = pollIntervalSeconds - (Time.realtimeSinceStartup - started);
                if (wait > 0f) yield return new WaitForSecondsRealtime(wait);
            }
        }

        /// <summary>Applies one fetch result. Public so it can be driven by tests.</summary>
        public void HandleResult(FetchResult result)
        {
            if (result.Success)
            {
                var diff = Sync.ApplySuccess(result.Snapshot, DateTime.UtcNow);
                if (!diff.IsEmpty || _firstSuccess)
                {
                    if (!diff.IsEmpty) Debug.Log("[K8sAR] Cluster update: " + diff);
                    ClusterChanged?.Invoke(diff, Sync.State);
                }
                _firstSuccess = false;
            }
            else
            {
                Sync.ApplyFailure(result.Error);
                if (Sync.ConsecutiveFailures == 1)
                    Debug.LogWarning($"[K8sAR] Backend unavailable ({result.Error}). Keeping last valid state; retrying every {pollIntervalSeconds}s.");
            }
            SyncStatusChanged?.Invoke(Sync);
        }
    }
}
