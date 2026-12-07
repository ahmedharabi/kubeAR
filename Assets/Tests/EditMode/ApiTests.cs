using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using K8sAR.API;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace K8sAR.Tests
{
    /// <summary>
    /// Exercises the real ClusterApi (UnityWebRequest) against a tiny in-process HTTP server
    /// that mimics the Express endpoint, including failure modes.
    /// </summary>
    public class ClusterApiTests
    {
        HttpListener _listener;
        Thread _thread;
        int _port;
        volatile int _status = 200;
        volatile string _body = TestData.SpecExample;
        volatile int _delayMs;

        [SetUp]
        public void SetUp()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            _port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{_port}/");
            _listener.Start();
            _thread = new Thread(Serve) { IsBackground = true };
            _thread.Start();
        }

        void Serve()
        {
            while (_listener != null && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = _listener.GetContext(); } catch { return; }
                if (_delayMs > 0) Thread.Sleep(_delayMs);
                var bytes = Encoding.UTF8.GetBytes(_body);
                // The listener may already be closed (e.g. after the client timed out): ignore late writes.
                try
                {
                    ctx.Response.StatusCode = _status;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    ctx.Response.Close();
                }
                catch { }
            }
        }

        [TearDown]
        public void TearDown()
        {
            var l = _listener; _listener = null;
            try { l?.Stop(); l?.Close(); } catch { }
        }

        string Url => $"http://localhost:{_port}/api/cluster";

        IEnumerator Fetch(ClusterApi api, System.Action<FetchResult> done)
        {
            // EditMode tests cannot yield AsyncOperations directly: poll them frame by frame instead.
            var e = api.Fetch(done);
            var deadline = System.DateTime.UtcNow.AddSeconds(15);
            while (e.MoveNext())
            {
                if (e.Current is UnityEngine.AsyncOperation op)
                    while (!op.isDone && System.DateTime.UtcNow < deadline) yield return null;
                else yield return e.Current;
            }
        }

        [UnityTest]
        public IEnumerator FetchesAndParsesCluster()
        {
            FetchResult r = default;
            yield return Fetch(new ClusterApi(Url), x => r = x);
            Assert.IsTrue(r.Success, r.Error);
            Assert.AreEqual("worker1", r.Snapshot.nodes[0].name);
            Assert.AreEqual("10.42.0.15", r.Snapshot.pods[0].ip);
        }

        [UnityTest]
        public IEnumerator ServerErrorIsReportedNotThrown()
        {
            _status = 500; _body = @"{""error"":""Failed to fetch cluster data""}";
            FetchResult r = default;
            yield return Fetch(new ClusterApi(Url), x => r = x);
            Assert.IsFalse(r.Success);
            StringAssert.Contains("500", r.Error);
        }

        [UnityTest]
        public IEnumerator MalformedBodyIsReported()
        {
            _body = "<html>proxy error</html>";
            FetchResult r = default;
            yield return Fetch(new ClusterApi(Url), x => r = x);
            Assert.IsFalse(r.Success);
            StringAssert.Contains("Invalid JSON", r.Error);
        }

        [UnityTest]
        public IEnumerator TimeoutIsReported()
        {
            _delayMs = 2500;
            FetchResult r = default;
            yield return Fetch(new ClusterApi(Url, timeoutSeconds: 1), x => r = x);
            Assert.IsFalse(r.Success);
        }

        [UnityTest]
        public IEnumerator UnreachableBackendIsReported()
        {
            FetchResult r = default;
            yield return Fetch(new ClusterApi("http://127.0.0.1:1/api/cluster", 2), x => r = x);
            Assert.IsFalse(r.Success);
            Assert.IsNotEmpty(r.Error);
        }
    }
}
