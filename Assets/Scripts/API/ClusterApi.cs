using System;
using System.Collections;
using K8sAR.Models;
using UnityEngine.Networking;

namespace K8sAR.API
{
    /// <summary>Outcome of one fetch: either a parsed snapshot or an error message.</summary>
    public struct FetchResult
    {
        public ClusterSnapshot Snapshot;
        public string Error;
        public bool Success => Snapshot != null && Error == null;

        public static FetchResult Ok(ClusterSnapshot s) => new FetchResult { Snapshot = s };
        public static FetchResult Fail(string error) => new FetchResult { Error = error };
    }

    /// <summary>Anything that can supply cluster snapshots (the real API, or a fake in tests).</summary>
    public interface IClusterDataSource
    {
        IEnumerator Fetch(Action<FetchResult> done);
    }

    /// <summary>
    /// Reads the cluster state from the Express backend (GET {baseUrl}/api/cluster).
    /// Read-only: Unity never talks to Kubernetes directly and never writes.
    /// </summary>
    public class ClusterApi : IClusterDataSource
    {
        public string Url { get; }
        public int TimeoutSeconds { get; }

        public ClusterApi(string url, int timeoutSeconds = 4)
        {
            Url = url;
            TimeoutSeconds = timeoutSeconds;
        }

        public IEnumerator Fetch(Action<FetchResult> done)
        {
            UnityWebRequest request;
            try
            {
                request = UnityWebRequest.Get(Url);
            }
            catch (Exception e) // malformed URL, insecure HTTP blocked, etc.
            {
                done(FetchResult.Fail(e.Message));
                yield break;
            }

            using (request)
            {
                request.timeout = TimeoutSeconds;
                request.SetRequestHeader("Accept", "application/json");
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    var code = request.responseCode > 0 ? $" (HTTP {request.responseCode})" : "";
                    done(FetchResult.Fail(request.error + code));
                    yield break;
                }

                try
                {
                    done(FetchResult.Ok(ClusterJson.Parse(request.downloadHandler.text)));
                }
                catch (FormatException e)
                {
                    done(FetchResult.Fail(e.Message));
                }
            }
        }
    }
}
