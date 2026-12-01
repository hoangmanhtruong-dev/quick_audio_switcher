using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace QuickAudioSwitcher.Core.Services;

public sealed class ObsAudioSetupException(string message) : Exception(message);

public static class ObsAudioSetup
{
    private const string GameKind = "wasapi_process_output_capture";
    private const string MicKind = "wasapi_input_capture";

    public static async Task<string> CreateSceneAsync(int port, string password, string window,
        string executable, string micId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        using var client = new ObsClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        await client.ConnectAsync(port, password, timeout.Token).ConfigureAwait(false);
        return await ConfigureSceneAsync(client.RequestAsync, window, executable, micId, timeout.Token).ConfigureAwait(false);
    }

    public static async Task<string> ConfigureSceneAsync(
        Func<string, object?, CancellationToken, Task<JsonElement>> request,
        string window, string executable, string micId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(micId);

        var kinds = await request("GetInputKindList", new { unversioned = true }, cancellationToken).ConfigureAwait(false);
        var available = kinds.GetProperty("inputKinds").EnumerateArray().Select(kind => kind.GetString()).ToHashSet();
        if (!available.Contains(GameKind) || !available.Contains(MicKind))
            throw new ObsAudioSetupException("OBS does not expose the required Windows audio capture sources.");

        var global = await request("GetSpecialInputs", null, cancellationToken).ConfigureAwait(false);
        foreach (var property in global.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(property.Value.GetString())) continue;
            var status = await request("GetInputMute", new { inputName = property.Value.GetString() }, cancellationToken).ConfigureAwait(false);
            if (!status.GetProperty("inputMuted").GetBoolean())
                throw new ObsAudioSetupException("Mute or disable all global Desktop Audio and Mic/Aux inputs in OBS, then retry.");
        }

        string scene = $"QAS {Path.GetFileNameWithoutExtension(executable)} {Guid.NewGuid().ToString("N")[..8]}";
        string game = $"{scene} - Game";
        string mic = $"{scene} - Mic";
        await request("CreateScene", new { sceneName = scene }, cancellationToken).ConfigureAwait(false);
        try
        {
            await request("CreateInput", new
            {
                sceneName = scene, inputName = game, inputKind = GameKind,
                inputSettings = new { window, priority = 2 }, sceneItemEnabled = true
            }, cancellationToken).ConfigureAwait(false);
            await request("CreateInput", new
            {
                sceneName = scene, inputName = mic, inputKind = MicKind,
                inputSettings = new { device_id = micId }, sceneItemEnabled = true
            }, cancellationToken).ConfigureAwait(false);
            return scene;
        }
        catch
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            foreach (var name in new[] { mic, game })
            {
                try { await request("RemoveInput", new { inputName = name }, cleanup.Token).ConfigureAwait(false); }
                catch (Exception) { /* The input may not have been created. */ }
            }
            try { await request("RemoveScene", new { sceneName = scene }, cleanup.Token).ConfigureAwait(false); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            throw;
        }
    }

    public static string EncodeWindow(string title, string className, string executable)
    {
        static string Escape(string value) => value.Replace("#", "#22").Replace(":", "#3A");
        return $"{Escape(title)}:{Escape(className)}:{Escape(executable)}";
    }

    public static string Authenticate(string password, string salt, string challenge)
    {
        static string Hash(string value) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        return Hash(Hash(password + salt) + challenge);
    }

    private sealed class ObsClient : IDisposable
    {
        private readonly ClientWebSocket _socket = new();

        public async Task ConnectAsync(int port, string password, CancellationToken cancellationToken)
        {
            _socket.Options.AddSubProtocol("obswebsocket.json");
            _socket.Options.Proxy = null;
            await _socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), cancellationToken).ConfigureAwait(false);
            var hello = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (hello.GetProperty("op").GetInt32() != 0)
                throw new ObsAudioSetupException("OBS WebSocket 5 did not send a Hello message.");

            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello.GetProperty("d").TryGetProperty("authentication", out var auth))
                identify["authentication"] = Authenticate(password, auth.GetProperty("salt").GetString()!,
                    auth.GetProperty("challenge").GetString()!);

            await SendAsync(1, identify, cancellationToken).ConfigureAwait(false);
            var identified = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (identified.GetProperty("op").GetInt32() != 2)
                throw new ObsAudioSetupException("OBS did not accept the WebSocket connection.");
        }

        public async Task<JsonElement> RequestAsync(string type, object? data, CancellationToken cancellationToken)
        {
            string requestId = Guid.NewGuid().ToString("N");
            await SendAsync(6, new { requestType = type, requestId, requestData = data ?? new { } }, cancellationToken).ConfigureAwait(false);
            while (true)
            {
                var message = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
                var response = message.GetProperty("d");
                if (message.GetProperty("op").GetInt32() != 7 || response.GetProperty("requestId").GetString() != requestId)
                    continue;

                var status = response.GetProperty("requestStatus");
                if (!status.GetProperty("result").GetBoolean())
                    throw new ObsAudioSetupException($"{type} failed (OBS {status.GetProperty("code").GetInt32()}).");
                return response.TryGetProperty("responseData", out var result) ? result : default;
            }
        }

        private Task SendAsync(int op, object data, CancellationToken token) =>
            _socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new { op, d = data })),
                WebSocketMessageType.Text, true, token);

        private async Task<JsonElement> ReceiveAsync(CancellationToken token)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            WebSocketReceiveResult result;
            do
            {
                result = await _socket.ReceiveAsync(new ArraySegment<byte>(chunk), token).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text)
                    throw new ObsAudioSetupException(result.CloseStatus == (WebSocketCloseStatus)4009
                        ? "OBS rejected the WebSocket password." : "OBS closed the WebSocket connection.");
                buffer.Write(chunk, 0, result.Count);
                if (buffer.Length > 1024 * 1024) throw new ObsAudioSetupException("OBS response exceeded 1 MB.");
            } while (!result.EndOfMessage);
            using var document = JsonDocument.Parse(buffer.ToArray());
            return document.RootElement.Clone();
        }

        public void Dispose() => _socket.Dispose();
    }
}
