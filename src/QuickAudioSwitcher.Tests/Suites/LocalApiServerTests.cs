using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Network;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class LocalApiServerTests : ITestSuite
    {
        public string Name => "LocalApiServer";
        public int Tier => 2;

        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_LocalApi_BearerAuth_RejectsMissingToken_Returns401", Test_LocalApi_BearerAuth_RejectsMissingToken_Returns401);
            registry.Add("Test_LocalApi_BearerAuth_RejectsInvalidToken_Returns401", Test_LocalApi_BearerAuth_RejectsInvalidToken_Returns401);
            registry.Add("Test_LocalApi_GetStatus_WithValidToken_Returns200", Test_LocalApi_GetStatus_WithValidToken_Returns200);
            registry.Add("Test_LocalApi_GetDevices_WithMockService", Test_LocalApi_GetDevices_WithMockService);
            registry.Add("Test_LocalApi_ChatMix_GetAndPost", Test_LocalApi_ChatMix_GetAndPost);
            registry.Add("Test_LocalApi_WebSocket_Handshake_UnauthorizedRejection", Test_LocalApi_WebSocket_Handshake_UnauthorizedRejection);
            registry.Add("Test_LocalApi_WebSocket_Handshake_QueryTokenAndWelcomeMessage", Test_LocalApi_WebSocket_Handshake_QueryTokenAndWelcomeMessage);
            registry.Add("Test_LocalApi_WebSocket_EventDispatching_OnChatMixChange", Test_LocalApi_WebSocket_EventDispatching_OnChatMixChange);
            registry.Add("Test_LocalApi_DeviceToggleMute_Endpoint", Test_LocalApi_DeviceToggleMute_Endpoint);
            registry.Add("Test_LocalApi_SessionVolume_Endpoint", Test_LocalApi_SessionVolume_Endpoint);
            registry.Add("Test_LocalApi_ServerStop_ReleasesPortCleanly", Test_LocalApi_ServerStop_ReleasesPortCleanly);
        }

        private static int GetAvailablePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private void Test_LocalApi_BearerAuth_RejectsMissingToken_Returns401()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");
            using var server = new LocalApiServer(port, token);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                var response = client.GetAsync($"http://127.0.0.1:{port}/api/v1/status").GetAwaiter().GetResult();

                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, "Unauthenticated request must return 401");
                Assert.IsTrue(response.Headers.Contains("WWW-Authenticate"), "Response must contain WWW-Authenticate header");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_BearerAuth_RejectsInvalidToken_Returns401()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");
            using var server = new LocalApiServer(port, token);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/v1/status");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "wrong_token_12345");

                var response = client.SendAsync(request).GetAwaiter().GetResult();
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, "Invalid token must return 401");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_GetStatus_WithValidToken_Returns200()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");
            var mockDevices = new MockAudioDeviceService();
            var mockSessions = new MockAudioSessionService();
            using var chatMix = new ChatMixEngine(mockSessions);

            using var server = new LocalApiServer(port, token, mockDevices, mockSessions, chatMix);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/v1/status");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = client.SendAsync(request).GetAwaiter().GetResult();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "Authorized request must return 200 OK");

                var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                var statusDto = JsonSerializer.Deserialize<ApiStatusDto>(json, _jsonOptions);

                Assert.NotNull(statusDto);
                Assert.AreEqual("running", statusDto!.Status);
                Assert.IsFalse(string.IsNullOrEmpty(statusDto.Version), "Version must not be empty");
                Assert.AreEqual(0.0f, statusDto.ChatMixBalance, "Default ChatMix balance must be 0.0f");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_GetDevices_WithMockService()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            var mockDevices = new MockAudioDeviceService();
            mockDevices.AddDevice(new AudioDeviceInfo(
                Id: "dev-render-speakers",
                Name: "Speakers",
                DisplayName: "Speakers (Realtek Audio)",
                CustomAlias: "Desk Speakers",
                DataFlow: EDataFlow.eRender,
                State: DeviceState.Active,
                IsDefaultConsole: true,
                IsDefaultCommunications: true,
                MasterVolume: 0.70f,
                IsMuted: false,
                IsHidden: false,
                CustomIcon: null
            ));
            mockDevices.AddDevice(new AudioDeviceInfo(
                Id: "dev-capture-mic",
                Name: "Microphone",
                DisplayName: "Microphone (HyperX SoloCast)",
                CustomAlias: "Stream Mic",
                DataFlow: EDataFlow.eCapture,
                State: DeviceState.Active,
                IsDefaultConsole: true,
                IsDefaultCommunications: true,
                MasterVolume: 0.85f,
                IsMuted: false,
                IsHidden: false,
                CustomIcon: null
            ));

            using var server = new LocalApiServer(port, token, deviceService: mockDevices);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/v1/devices");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = client.SendAsync(request).GetAwaiter().GetResult();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

                var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                var devices = JsonSerializer.Deserialize<List<ApiDeviceDto>>(json, _jsonOptions);

                Assert.NotNull(devices);
                Assert.AreEqual(2, devices!.Count, "Must return 2 devices");

                var renderDev = devices.FirstOrDefault(d => d.Id == "dev-render-speakers");
                Assert.NotNull(renderDev);
                Assert.AreEqual("render", renderDev!.DataFlow);
                Assert.AreEqual("Desk Speakers", renderDev.CustomAlias);
                Assert.AreApproximatelyEqual(0.70f, renderDev.MasterVolume, 1e-3f);

                var captureDev = devices.FirstOrDefault(d => d.Id == "dev-capture-mic");
                Assert.NotNull(captureDev);
                Assert.AreEqual("capture", captureDev!.DataFlow);
                Assert.AreEqual("Stream Mic", captureDev.CustomAlias);
                Assert.AreApproximatelyEqual(0.85f, captureDev.MasterVolume, 1e-3f);
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_ChatMix_GetAndPost()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            var mockSessions = new MockAudioSessionService();
            using var chatMix = new ChatMixEngine(mockSessions);

            using var server = new LocalApiServer(port, token, chatMixEngine: chatMix);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();

                // 1. GET /api/v1/chatmix initially
                using (var getReq = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/v1/chatmix"))
                {
                    getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    var getResp = client.SendAsync(getReq).GetAwaiter().GetResult();
                    Assert.AreEqual(HttpStatusCode.OK, getResp.StatusCode);

                    var json = getResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var dto = JsonSerializer.Deserialize<ChatMixDto>(json, _jsonOptions);
                    Assert.NotNull(dto);
                    Assert.AreEqual(0.0f, dto!.Balance);
                    Assert.AreEqual(1.0f, dto.GameVolumeScale);
                    Assert.AreEqual(1.0f, dto.ChatVolumeScale);
                    Assert.IsFalse(dto.IsActive);
                }

                // 2. POST /api/v1/chatmix to set balance = -0.5f (prioritize game, duck chat)
                using (var postReq = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/v1/chatmix"))
                {
                    postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    postReq.Content = new StringContent("{\"balance\": -0.5}", Encoding.UTF8, "application/json");

                    var postResp = client.SendAsync(postReq).GetAwaiter().GetResult();
                    Assert.AreEqual(HttpStatusCode.OK, postResp.StatusCode);

                    var json = postResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var dto = JsonSerializer.Deserialize<ChatMixDto>(json, _jsonOptions);
                    Assert.NotNull(dto);
                    Assert.AreApproximatelyEqual(-0.5f, dto!.Balance, 1e-3f);
                    Assert.AreApproximatelyEqual(1.0f, dto.GameVolumeScale, 1e-3f);
                    Assert.AreApproximatelyEqual(0.125f, dto.ChatVolumeScale, 1e-3f);
                    Assert.IsTrue(dto.IsActive);
                    Assert.AreApproximatelyEqual(-0.5f, chatMix.Balance, 1e-3f);
                }

                // 3. POST /api/v1/chatmix with delta = +0.1f (nudge towards center)
                using (var postReq = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/v1/chatmix"))
                {
                    postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    postReq.Content = new StringContent("{\"delta\": 0.1}", Encoding.UTF8, "application/json");

                    var postResp = client.SendAsync(postReq).GetAwaiter().GetResult();
                    Assert.AreEqual(HttpStatusCode.OK, postResp.StatusCode);

                    var json = postResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var dto = JsonSerializer.Deserialize<ChatMixDto>(json, _jsonOptions);
                    Assert.NotNull(dto);
                    Assert.AreApproximatelyEqual(-0.4f, dto!.Balance, 1e-3f);
                }

                // 4. POST /api/v1/chatmix with reset = true
                using (var postReq = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/v1/chatmix"))
                {
                    postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    postReq.Content = new StringContent("{\"reset\": true}", Encoding.UTF8, "application/json");

                    var postResp = client.SendAsync(postReq).GetAwaiter().GetResult();
                    Assert.AreEqual(HttpStatusCode.OK, postResp.StatusCode);

                    var json = postResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var dto = JsonSerializer.Deserialize<ChatMixDto>(json, _jsonOptions);
                    Assert.NotNull(dto);
                    Assert.AreEqual(0.0f, dto!.Balance);
                    Assert.AreEqual(1.0f, dto.GameVolumeScale);
                    Assert.AreEqual(1.0f, dto.ChatVolumeScale);
                    Assert.IsFalse(dto.IsActive);
                    Assert.AreEqual(0.0f, chatMix.Balance);
                }
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_WebSocket_Handshake_UnauthorizedRejection()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            using var server = new LocalApiServer(port, token);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var ws = new ClientWebSocket();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

                bool rejected = false;
                try
                {
                    // No token supplied
                    ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), cts.Token).GetAwaiter().GetResult();
                }
                catch (WebSocketException)
                {
                    rejected = true;
                }

                Assert.IsTrue(rejected, "WebSocket upgrade without authorization token must be rejected");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_WebSocket_Handshake_QueryTokenAndWelcomeMessage()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            using var server = new LocalApiServer(port, token);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var ws = new ClientWebSocket();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                // Connect using query token fallback
                ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws?token={token}"), cts.Token).GetAwaiter().GetResult();
                Assert.AreEqual(WebSocketState.Open, ws.State, "WebSocket connection must be Open");

                // Receive welcome message
                var buffer = new byte[2048];
                var result = ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).GetAwaiter().GetResult();

                Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                Assert.IsTrue(text.Contains("\"connected\""), "Initial WebSocket event should be 'connected'");

                // Send ping and expect pong
                var pingBytes = Encoding.UTF8.GetBytes("{\"type\":\"ping\"}");
                ws.SendAsync(new ArraySegment<byte>(pingBytes), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();

                var pongResult = ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).GetAwaiter().GetResult();
                var pongText = Encoding.UTF8.GetString(buffer, 0, pongResult.Count);
                Assert.IsTrue(pongText.Contains("\"pong\""), "Server should respond to ping with pong");

                ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", cts.Token).GetAwaiter().GetResult();
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_WebSocket_EventDispatching_OnChatMixChange()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            var mockSessions = new MockAudioSessionService();
            using var chatMix = new ChatMixEngine(mockSessions);

            using var server = new LocalApiServer(port, token, chatMixEngine: chatMix);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var ws = new ClientWebSocket();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws?token={token}"), cts.Token).GetAwaiter().GetResult();
                Assert.AreEqual(WebSocketState.Open, ws.State);

                // Drain the initial welcome message
                var buffer = new byte[4096];
                var initResult = ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).GetAwaiter().GetResult();
                Assert.IsTrue(Encoding.UTF8.GetString(buffer, 0, initResult.Count).Contains("\"connected\""));

                // Trigger ChatMix change
                chatMix.SetBalance(0.5f);

                // Receive event broadcast
                var eventResult = ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).GetAwaiter().GetResult();
                var eventText = Encoding.UTF8.GetString(buffer, 0, eventResult.Count);

                Assert.IsTrue(eventText.Contains("\"chatmix_changed\""), "WebSocket client must receive 'chatmix_changed' event");
                Assert.IsTrue(eventText.Contains("0.5"), "Event data must reflect balance 0.5");

                ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", cts.Token).GetAwaiter().GetResult();
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_DeviceToggleMute_Endpoint()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            var mockDevices = new MockAudioDeviceService();
            mockDevices.AddDevice(new AudioDeviceInfo(
                Id: "dev-render-1",
                Name: "Speakers",
                DisplayName: "Speakers (Realtek)",
                DataFlow: EDataFlow.eRender,
                State: DeviceState.Active,
                IsDefaultConsole: true,
                IsDefaultCommunications: true,
                MasterVolume: 0.8f,
                IsMuted: false,
                IsHidden: false,
                CustomAlias: null,
                CustomIcon: null
            ));

            using var server = new LocalApiServer(port, token, deviceService: mockDevices);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/v1/devices/toggle-mute");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent("{\"dataFlow\": \"render\"}", Encoding.UTF8, "application/json");

                var response = client.SendAsync(request).GetAwaiter().GetResult();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

                var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                var toggleResp = JsonSerializer.Deserialize<DeviceToggleMuteResponse>(json, _jsonOptions);

                Assert.NotNull(toggleResp);
                Assert.IsTrue(toggleResp!.Success);
                Assert.IsTrue(toggleResp.IsMuted, "Mute toggle should set isMuted to true");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_SessionVolume_Endpoint()
        {
            int port = GetAvailablePort();
            string token = "test_token_" + Guid.NewGuid().ToString("N");

            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("spotify_session", 7777, "spotify.exe", volume: 0.8f);

            using var server = new LocalApiServer(port, token, sessionService: mockSessions);
            server.StartAsync().GetAwaiter().GetResult();

            try
            {
                using var client = new HttpClient();
                using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/v1/sessions/volume");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent("{\"processName\": \"spotify.exe\", \"volumePercent\": 45}", Encoding.UTF8, "application/json");

                var response = client.SendAsync(request).GetAwaiter().GetResult();
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

                var session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "spotify_session");
                Assert.AreApproximatelyEqual(0.45f, session.Volume, 1e-2f, "Session volume should be set to 45%");
            }
            finally
            {
                server.StopAsync().GetAwaiter().GetResult();
            }
        }

        private void Test_LocalApi_ServerStop_ReleasesPortCleanly()
        {
            int port = GetAvailablePort();
            string token = "token_reboot_test";

            // Start first server
            var server1 = new LocalApiServer(port, token);
            server1.StartAsync().GetAwaiter().GetResult();
            Assert.IsTrue(server1.IsRunning);

            // Stop first server
            server1.StopAsync().GetAwaiter().GetResult();
            Assert.IsFalse(server1.IsRunning);

            // Start second server on exact same port to verify clean release
            using var server2 = new LocalApiServer(port, token);
            server2.StartAsync().GetAwaiter().GetResult();
            Assert.IsTrue(server2.IsRunning);
            server2.StopAsync().GetAwaiter().GetResult();
        }
    }
}
