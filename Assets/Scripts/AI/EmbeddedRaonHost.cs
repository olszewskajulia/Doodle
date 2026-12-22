using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Doodle.AI
{
    /// <summary>
    /// Launches and manages the bundled KRAFTON Raon-1-nano llama-server directly from
    /// Application.streamingAssetsPath/Raon so the game runs Raon out-of-the-box with zero
    /// external installation. Cleanly terminates the child process on exit/domain reload.
    /// </summary>
    public class EmbeddedRaonHost : MonoBehaviour
    {
        public const int DefaultEmbeddedPort = 18080;

        [Header("Embedded Runtime Paths (relative to StreamingAssets/Raon)")]
        public string serverExeRelative = "bin/llama-server.exe";
        public string modelFileRelative = "raon-1-nano-Q4_K_M.gguf";
        public int port = DefaultEmbeddedPort;
        public int contextSize = 4096;

        public bool IsBundledAvailable { get; private set; }
        public bool IsStarting { get; private set; }
        public bool IsReady { get; private set; }
        public string StatusMessage { get; private set; } = "Inicjalizacja...";
        public string EmbeddedChatUrl => $"http://127.0.0.1:{port}/v1/chat/completions";
        public string EmbeddedHealthUrl => $"http://127.0.0.1:{port}/health";

        public event Action ReadyStateChanged;

        private static Process _sharedProcess;
        private bool _stopRequested;

        private void Awake()
        {
            CheckBundlePaths(out _, out _);
#if UNITY_EDITOR
            AssemblyReloadEvents.beforeAssemblyReload -= StopSharedProcess;
            AssemblyReloadEvents.beforeAssemblyReload += StopSharedProcess;
            EditorApplication.playModeStateChanged -= OnEditorPlayModeChanged;
            EditorApplication.playModeStateChanged += OnEditorPlayModeChanged;
#endif
        }

        private void Start()
        {
            _ = EnsureStartedAsync();
        }

        private void OnApplicationQuit()
        {
            _stopRequested = true;
            StopSharedProcess();
        }

        private void OnDestroy()
        {
            _stopRequested = true;
            StopSharedProcess();
        }

#if UNITY_EDITOR
        private static void OnEditorPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                StopSharedProcess();
            }
        }
#endif

        public bool CheckBundlePaths(out string exePath, out string modelPath)
        {
            string baseDir = Path.Combine(Application.streamingAssetsPath, "Raon");
            exePath = Path.Combine(baseDir, serverExeRelative);
            modelPath = Path.Combine(baseDir, modelFileRelative);
            IsBundledAvailable = File.Exists(exePath) && File.Exists(modelPath);
            return IsBundledAvailable;
        }

        public async Task<bool> EnsureStartedAsync()
        {
            if (IsReady) return true;
            if (!CheckBundlePaths(out string exePath, out string modelPath))
            {
                StatusMessage = "Brak wbudowanego modelu Raon";
                ReadyStateChanged?.Invoke();
                return false;
            }

            // Reuse if already healthy on our embedded port
            if (await ProbeHealthAsync())
            {
                IsReady = true;
                IsStarting = false;
                StatusMessage = "Raon Online (wbudowany)";
                ReadyStateChanged?.Invoke();
                return true;
            }

            if (IsStarting)
            {
                return await WaitForHealthLoopAsync(45);
            }

            IsStarting = true;
            StatusMessage = "Ładowanie modelu Raon-1-nano...";
            ReadyStateChanged?.Invoke();

            try
            {
                StopSharedProcess();

                int threads = Mathf.Clamp(Environment.ProcessorCount - 2, 2, 10);
                string args =
                    $"-m \"{modelPath}\" --host 127.0.0.1 --port {port} --alias Raon-1-nano " +
                    $"--ctx-size {contextSize} --parallel 1 --threads {threads} " +
                    "--reasoning off --chat-template-kwargs \"{\\\"enable_thinking\\\":false}\" " +
                    "--temp 0.25 --presence-penalty 1.2";

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? Application.streamingAssetsPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                proc.OutputDataReceived += (_, __) => { };
                proc.ErrorDataReceived += (_, __) => { };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                _sharedProcess = proc;

                bool ready = await WaitForHealthLoopAsync(45);
                IsStarting = false;
                IsReady = ready;
                StatusMessage = ready ? "Raon Online (wbudowany)" : "Raon: przekroczono czas startu";
                ReadyStateChanged?.Invoke();
                return ready;
            }
            catch (Exception ex)
            {
                IsStarting = false;
                IsReady = false;
                StatusMessage = "Błąd startu Raon: " + ex.Message;
                ReadyStateChanged?.Invoke();
                return false;
            }
        }

        private async Task<bool> WaitForHealthLoopAsync(int maxSeconds)
        {
            float deadline = Time.realtimeSinceStartup + maxSeconds;
            while (!_stopRequested && Time.realtimeSinceStartup < deadline)
            {
                if (_sharedProcess != null && _sharedProcess.HasExited)
                {
                    return false;
                }

                if (await ProbeHealthAsync())
                {
                    return true;
                }

                await Task.Delay(400);
            }
            return false;
        }

        private async Task<bool> ProbeHealthAsync()
        {
            try
            {
                using (var req = UnityWebRequest.Get(EmbeddedHealthUrl))
                {
                    req.timeout = 2;
                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        if (_stopRequested) return false;
                        await Task.Yield();
                    }

                    if (req.result == UnityWebRequest.Result.Success && req.responseCode == 200)
                    {
                        string text = req.downloadHandler.text ?? string.Empty;
                        return text.Contains("ok") || text.Contains("no slot") || text.Length == 0;
                    }
                }
            }
            catch
            {
                // Still warming up
            }
            return false;
        }

        public static void StopSharedProcess()
        {
            if (_sharedProcess == null) return;
            try
            {
                if (!_sharedProcess.HasExited)
                {
                    _sharedProcess.Kill();
                    _sharedProcess.WaitForExit(1500);
                }
            }
            catch
            {
                // Process already exited
            }
            finally
            {
                try { _sharedProcess.Dispose(); } catch { }
                _sharedProcess = null;
            }
        }
    }
}
