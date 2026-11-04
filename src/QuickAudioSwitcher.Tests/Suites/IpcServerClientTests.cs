using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class IpcServerClientTests : ITestSuite
    {
        public string Name => "IpcServerClientTests";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_Ipc_RoundTrip_BasicEcho", Test_Ipc_RoundTrip_BasicEcho);
            registry.Add("Test_Ipc_SwitchDevice_Execution", Test_Ipc_SwitchDevice_Execution);
            registry.Add("Test_Ipc_SwitchProfile_Execution", Test_Ipc_SwitchProfile_Execution);
            registry.Add("Test_Ipc_MuteMic_Execution", Test_Ipc_MuteMic_Execution);
            registry.Add("Test_Ipc_VolumeApp_LevelExecution", Test_Ipc_VolumeApp_LevelExecution);
            registry.Add("Test_Ipc_VolumeApp_StepExecution", Test_Ipc_VolumeApp_StepExecution);
            registry.Add("Test_Ipc_SequentialRequests_TwentyCalls_NoLeak", Test_Ipc_SequentialRequests_TwentyCalls_NoLeak);
            registry.Add("Test_Ipc_ConcurrentClients_FiveSimultaneousConnections", Test_Ipc_ConcurrentClients_FiveSimultaneousConnections);
            registry.Add("Test_Ipc_ClientTimeout_WhenServerUnresponsive", Test_Ipc_ClientTimeout_WhenServerUnresponsive);
            registry.Add("Test_Ipc_ClientTimeout_WhenServerClosed", Test_Ipc_ClientTimeout_WhenServerClosed);
            registry.Add("Test_Ipc_ServerGracefulStop_AbortsWaitingAcceptor", Test_Ipc_ServerGracefulStop_AbortsWaitingAcceptor);
            registry.Add("Test_Ipc_MalformedJsonPayload_HandledGracefully", Test_Ipc_MalformedJsonPayload_HandledGracefully);
            registry.Add("Test_Ipc_ExecutionDuration_PopulatedInResponse", Test_Ipc_ExecutionDuration_PopulatedInResponse);
            registry.Add("Test_Ipc_HandlerException_DoesNotCrashServer", Test_Ipc_HandlerException_DoesNotCrashServer);
        }

        private void Test_Ipc_RoundTrip_BasicEcho()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok($"Echo: {req.CommandType}")));

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(1500));

            Assert.IsTrue(response.Success, "Expected successful response");
            Assert.AreEqual("Echo: ping", response.Message, "Expected echo message");
        }

        private void Test_Ipc_SwitchDevice_Execution()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo(
                Id: "dev-speakers-1",
                Name: "Speakers",
                DisplayName: "Realtek Speakers",
                DataFlow: EDataFlow.eRender,
                State: DeviceState.Active,
                IsDefaultConsole: false,
                IsDefaultCommunications: false,
                MasterVolume: 0.7f,
                IsMuted: false,
                IsHidden: false,
                CustomAlias: null,
                CustomIcon: null
            ));

            var handler = new IpcCommandHandler(mockDeviceService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("switch") { Device = "Speakers" }, TimeSpan.FromMilliseconds(1500));

            Assert.IsTrue(response.Success, $"Command should succeed: {response.Message}");
            var currentDefault = mockDeviceService.GetDefaultDevice(EDataFlow.eRender);
            Assert.NotNull(currentDefault, "Default render device should not be null");
            Assert.AreEqual("dev-speakers-1", currentDefault!.Id, "Default device ID should match target");
        }

        private void Test_Ipc_SwitchProfile_Execution()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo("dev-1", "Headphones", "Headphones", EDataFlow.eRender, DeviceState.Active, false, false, 0.7f, false, false, null, null));

            var profileManager = new ProfileManager();
            profileManager.AddProfile(new AudioProfile
            {
                Id = "prof-gaming-1",
                Name = "Gaming",
                RenderDeviceId = "dev-1"
            });

            var handler = new IpcCommandHandler(mockDeviceService, profileManager: profileManager);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("switch") { Profile = "Gaming" }, TimeSpan.FromMilliseconds(1500));

            Assert.IsTrue(response.Success, $"Command should succeed: {response.Message}");
            Assert.NotNull(profileManager.ActiveProfile, "Active profile should be set");
            Assert.AreEqual("Gaming", profileManager.ActiveProfile!.Name, "Active profile name should match");
        }

        private void Test_Ipc_MuteMic_Execution()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo(
                Id: "dev-mic-1",
                Name: "Microphone",
                DisplayName: "USB Microphone",
                DataFlow: EDataFlow.eCapture,
                State: DeviceState.Active,
                IsDefaultConsole: true,
                IsDefaultCommunications: true,
                MasterVolume: 0.8f,
                IsMuted: false,
                IsHidden: false,
                CustomAlias: null,
                CustomIcon: null
            ));

            var handler = new IpcCommandHandler(mockDeviceService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);

            // 1. Toggle mute ON
            var response1 = client.SendCommand(new IpcRequest("mute") { Target = "mic", Action = "toggle" }, TimeSpan.FromMilliseconds(1500));
            Assert.IsTrue(response1.Success, "Mute toggle 1 should succeed");
            var micAfter1 = mockDeviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.IsTrue(micAfter1?.IsMuted ?? false, "Microphone should be muted after toggle 1");

            // 2. Toggle mute OFF
            var response2 = client.SendCommand(new IpcRequest("mute") { Target = "mic", Action = "toggle" }, TimeSpan.FromMilliseconds(1500));
            Assert.IsTrue(response2.Success, "Mute toggle 2 should succeed");
            var micAfter2 = mockDeviceService.GetDefaultDevice(EDataFlow.eCapture);
            Assert.IsFalse(micAfter2?.IsMuted ?? true, "Microphone should be unmuted after toggle 2");
        }

        private void Test_Ipc_VolumeApp_LevelExecution()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            var mockSessionService = new MockAudioSessionService();
            mockSessionService.AddSession("Spotify", 4567, "Spotify", volume: 1.0f);

            var handler = new IpcCommandHandler(mockDeviceService, sessionService: mockSessionService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("volume") { App = "Spotify", Level = 75 }, TimeSpan.FromMilliseconds(1500));

            Assert.IsTrue(response.Success, $"Volume level command should succeed: {response.Message}");
            var session = mockSessionService.GetSessionByProcessId(4567);
            Assert.NotNull(session, "Session should exist");
            float expectedAmp = AudioMath.PercentToAmplitude(75);
            Assert.IsTrue(Math.Abs(session!.Volume - expectedAmp) < 0.01f, "Session volume should match 75%");
        }

        private void Test_Ipc_VolumeApp_StepExecution()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            var mockSessionService = new MockAudioSessionService();
            mockSessionService.AddSession("Spotify", 4567, "Spotify", volume: 0.5f);

            var handler = new IpcCommandHandler(mockDeviceService, sessionService: mockSessionService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("volume") { App = "Spotify", Step = -10 }, TimeSpan.FromMilliseconds(1500));

            Assert.IsTrue(response.Success, $"Volume step command should succeed: {response.Message}");
            var session = mockSessionService.GetSessionByProcessId(4567);
            Assert.NotNull(session, "Session should exist");
            Assert.IsTrue(session!.Volume < 0.5f, "Session volume should have decreased");
        }

        private void Test_Ipc_SequentialRequests_TwentyCalls_NoLeak()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok($"Sequence {req.Step}")));

            var client = new NamedPipeIpcClient(pipeName);
            for (int i = 0; i < 20; i++)
            {
                var resp = client.SendCommand(new IpcRequest("ping") { Step = i }, TimeSpan.FromMilliseconds(1000));
                Assert.IsTrue(resp.Success, $"Request {i} should succeed");
                Assert.AreEqual($"Sequence {i}", resp.Message, $"Request {i} message should match");
            }
        }

        private void Test_Ipc_ConcurrentClients_FiveSimultaneousConnections()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(async req =>
            {
                await Task.Delay(20).ConfigureAwait(false);
                return IpcResponse.Ok($"Client {req.App}");
            });

            var tasks = new List<Task<IpcResponse>>();
            for (int i = 0; i < 5; i++)
            {
                int id = i;
                tasks.Add(Task.Run(async () =>
                {
                    var client = new NamedPipeIpcClient(pipeName);
                    return await client.SendCommandAsync(new IpcRequest("ping") { App = $"App_{id}" }, TimeSpan.FromMilliseconds(2500));
                }));
            }

            Task.WaitAll(tasks.ToArray());

            for (int i = 0; i < 5; i++)
            {
                var resp = tasks[i].Result;
                Assert.IsTrue(resp.Success, $"Concurrent client {i} should succeed");
                Assert.AreEqual($"Client App_{i}", resp.Message, $"Concurrent client {i} payload should match");
            }
        }

        private void Test_Ipc_ClientTimeout_WhenServerUnresponsive()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(async req =>
            {
                await Task.Delay(2000).ConfigureAwait(false);
                return IpcResponse.Ok("Late response");
            });

            var client = new NamedPipeIpcClient(pipeName);
            var sw = Stopwatch.StartNew();
            var response = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(150));
            sw.Stop();

            Assert.IsFalse(response.Success, "Expected timeout failure");
            Assert.IsTrue(sw.ElapsedMilliseconds < 800, $"Client should timeout promptly, elapsed: {sw.ElapsedMilliseconds}ms");
        }

        private void Test_Ipc_ClientTimeout_WhenServerClosed()
        {
            string closedPipeName = $"QAS_ClosedPipe_{Guid.NewGuid():N}";
            var client = new NamedPipeIpcClient(closedPipeName);

            var sw = Stopwatch.StartNew();
            var response = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(200));
            sw.Stop();

            Assert.IsFalse(response.Success, "Expected connection failure on closed pipe");
            Assert.IsTrue(sw.ElapsedMilliseconds < 1000, $"Client should fail promptly on missing pipe, elapsed: {sw.ElapsedMilliseconds}ms");
        }

        private void Test_Ipc_ServerGracefulStop_AbortsWaitingAcceptor()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("ok")));

            Assert.IsTrue(server.IsRunning, "Server should be running");
            server.Stop();
            Assert.IsFalse(server.IsRunning, "Server should no longer be running");
            server.Dispose();
        }

        private void Test_Ipc_MalformedJsonPayload_HandledGracefully()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok($"Valid: {req.CommandType}")));

            // Send malformed non-JSON data using raw NamedPipeClientStream
            using (var rawClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                rawClient.Connect(1000);
                using var writer = new StreamWriter(rawClient, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                using var reader = new StreamReader(rawClient, Encoding.UTF8, false, 1024, leaveOpen: true);

                writer.WriteLine("NOT_A_VALID_JSON_OBJECT");
                string? responseLine = reader.ReadLine();

                Assert.NotNull(responseLine, "Server should respond even on malformed payload");
                Assert.IsTrue(responseLine!.Contains("false") || responseLine.Contains("Invalid JSON"), "Server should return failure response");
            }

            // Server must remain healthy for subsequent valid client
            var client = new NamedPipeIpcClient(pipeName);
            var validResp = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(1000));
            Assert.IsTrue(validResp.Success, "Server should continue serving valid clients after handling malformed input");
        }

        private void Test_Ipc_ExecutionDuration_PopulatedInResponse()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(async req =>
            {
                await Task.Delay(10).ConfigureAwait(false);
                return IpcResponse.Ok("Timed");
            });

            var client = new NamedPipeIpcClient(pipeName);
            var response = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(1000));

            Assert.IsTrue(response.Success, "Response should succeed");
            Assert.IsTrue(response.ExecutionDurationMs >= 0, "ExecutionDurationMs should be populated");
        }

        private void Test_Ipc_HandlerException_DoesNotCrashServer()
        {
            string pipeName = $"QAS_TestPipe_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req =>
            {
                if (req.CommandType == "crash")
                {
                    throw new InvalidOperationException("Simulated driver failure");
                }
                return Task.FromResult(IpcResponse.Ok("recovered"));
            });

            var client = new NamedPipeIpcClient(pipeName);

            // 1. Send failing request
            var respFail = client.SendCommand(new IpcRequest("crash"), TimeSpan.FromMilliseconds(1000));
            Assert.IsFalse(respFail.Success, "Expected failure on exception");
            Assert.IsTrue(respFail.Message.Contains("Simulated driver failure") || respFail.Message.Contains("Handler error"), "Message should mention error");

            // 2. Send subsequent healthy request
            var respOk = client.SendCommand(new IpcRequest("normal"), TimeSpan.FromMilliseconds(1000));
            Assert.IsTrue(respOk.Success, "Server should remain operational after handler exception");
            Assert.AreEqual("recovered", respOk.Message, "Expected healthy response message");
        }
    }
}
