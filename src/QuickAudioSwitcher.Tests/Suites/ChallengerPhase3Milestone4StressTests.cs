using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerPhase3Milestone4StressTests : ITestSuite
    {
        public string Name => "ChallengerPhase3Milestone4Stress";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            // Category 1: High-Throughput Burst Stress (NamedPipeIpcServer)
            registry.Add("CHAL_P3_M4_01_Ipc_100_RapidSequentialCalls_Sub15msAverage", Test_Ipc_100_RapidSequentialCalls_Sub15msAverage);
            registry.Add("CHAL_P3_M4_02_Ipc_100_ConcurrentCalls_10Threads_ZeroDeadlocks_ZeroDropped", Test_Ipc_100_ConcurrentCalls_10Threads_ZeroDeadlocks_ZeroDropped);
            registry.Add("CHAL_P3_M4_03_Ipc_50_SimultaneousBurstClients_Stampede", Test_Ipc_50_SimultaneousBurstClients_Stampede);
            registry.Add("CHAL_P3_M4_04_Ipc_Throughput_SustainedBurst_HighLoad", Test_Ipc_Throughput_SustainedBurst_HighLoad);

            // Category 2: CLI Argument Parser Stress & Edge Cases
            registry.Add("CHAL_P3_M4_05_Cli_BizarreQuoteNesting_Tokens", Test_Cli_BizarreQuoteNesting_Tokens);
            registry.Add("CHAL_P3_M4_06_Cli_SpacesInDeviceProfileAndAppNames", Test_Cli_SpacesInDeviceProfileAndAppNames);
            registry.Add("CHAL_P3_M4_07_Cli_ExtremeVolumeNumbers_BoundariesAndOverflows", Test_Cli_ExtremeVolumeNumbers_BoundariesAndOverflows);
            registry.Add("CHAL_P3_M4_08_Cli_MissingAndConflictingArguments", Test_Cli_MissingAndConflictingArguments);
            registry.Add("CHAL_P3_M4_09_Cli_FlagPrefixesAndCaseInsensitivityPermutations", Test_Cli_FlagPrefixesAndCaseInsensitivityPermutations);
            registry.Add("CHAL_P3_M4_10_Cli_RawCommandLineTokenization_Stress", Test_Cli_RawCommandLineTokenization_Stress);

            // Category 3: URI Scheme Parser Stress & Edge Cases
            registry.Add("CHAL_P3_M4_11_Uri_MalformedSchemes_Resilience", Test_Uri_MalformedSchemes_Resilience);
            registry.Add("CHAL_P3_M4_12_Uri_QueryParameterPermutations_Invariance", Test_Uri_QueryParameterPermutations_Invariance);
            registry.Add("CHAL_P3_M4_13_Uri_SpacesAndPercentEncoding", Test_Uri_SpacesAndPercentEncoding);
            registry.Add("CHAL_P3_M4_14_Uri_MissingAndConflictingParameters", Test_Uri_MissingAndConflictingParameters);
            registry.Add("CHAL_P3_M4_15_Uri_ExtremeVolumeNumbers_Validation", Test_Uri_ExtremeVolumeNumbers_Validation);

            // Category 4: Abnormal Disconnection & Reconnection Resilience
            registry.Add("CHAL_P3_M4_16_Ipc_AbnormalDisconnect_ZeroBytes_ServerRemainsHealthy", Test_Ipc_AbnormalDisconnect_ZeroBytes_ServerRemainsHealthy);
            registry.Add("CHAL_P3_M4_17_Ipc_AbnormalDisconnect_PartialJson_ServerRemainsHealthy", Test_Ipc_AbnormalDisconnect_PartialJson_ServerRemainsHealthy);
            registry.Add("CHAL_P3_M4_18_Ipc_AbnormalDisconnect_ClientDropsBeforeReadingResponse", Test_Ipc_AbnormalDisconnect_ClientDropsBeforeReadingResponse);
            registry.Add("CHAL_P3_M4_19_Ipc_RapidConnectDisconnectTorture_50Cycles", Test_Ipc_RapidConnectDisconnectTorture_50Cycles);
            registry.Add("CHAL_P3_M4_20_Ipc_HugePayloadGarbage_Resilience", Test_Ipc_HugePayloadGarbage_Resilience);

            // Category 5: Secondary Process Turnaround Latency Verification (<150ms and <50ms)
            registry.Add("CHAL_P3_M4_21_Ipc_DispatchTurnaroundLatency_StrictlySub50ms", Test_Ipc_DispatchTurnaroundLatency_StrictlySub50ms);
            registry.Add("CHAL_P3_M4_22_Ipc_EndToEndSecondaryDispatch_FullPipelineTurnaround", Test_Ipc_EndToEndSecondaryDispatch_FullPipelineTurnaround);
            registry.Add("CHAL_P3_M4_23_Ipc_FullCommandHandler_ExecutionDurations_AccurateMetrics", Test_Ipc_FullCommandHandler_ExecutionDurations_AccurateMetrics);
        }

        #region Category 1: High-Throughput Burst Stress

        private void Test_Ipc_100_RapidSequentialCalls_Sub15msAverage()
        {
            string pipeName = $"QAS_BurstSeq_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            int serverProcessedCount = 0;
            server.Start(req =>
            {
                Interlocked.Increment(ref serverProcessedCount);
                return Task.FromResult(IpcResponse.Ok($"Processed {req.CommandType}"));
            });

            var client = new NamedPipeIpcClient(pipeName);
            const int totalCalls = 100;
            var latencies = new List<double>(totalCalls);
            var swTotal = Stopwatch.StartNew();

            for (int i = 0; i < totalCalls; i++)
            {
                var swCall = Stopwatch.StartNew();
                var response = client.SendCommand(new IpcRequest("ping") { Device = $"seq_{i}" }, TimeSpan.FromMilliseconds(2000));
                swCall.Stop();

                Assert.IsTrue(response.Success, $"Sequential call #{i} failed: {response.Message}");
                latencies.Add(swCall.Elapsed.TotalMilliseconds);
            }
            swTotal.Stop();

            double avgLatency = latencies.Average();
            double p95Latency = latencies.OrderBy(x => x).ElementAt((int)(totalCalls * 0.95));
            double maxLatency = latencies.Max();

            Assert.AreEqual(totalCalls, serverProcessedCount, "Server should have processed all 100 sequential requests");
            Assert.IsTrue(avgLatency < 15.0, $"Average latency must be sub-15ms. Actual: {avgLatency:F2}ms (p95: {p95Latency:F2}ms, max: {maxLatency:F2}ms)");
        }

        private void Test_Ipc_100_ConcurrentCalls_10Threads_ZeroDeadlocks_ZeroDropped()
        {
            string pipeName = $"QAS_BurstConc_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            int serverProcessedCount = 0;
            server.Start(req =>
            {
                Interlocked.Increment(ref serverProcessedCount);
                return Task.FromResult(IpcResponse.Ok($"OK_{req.CommandType}"));
            });

            // Warm up server to ensure named pipe instance is initialized in kernel
            var warmupClient = new NamedPipeIpcClient(pipeName);
            var warmupResp = warmupClient.SendCommand(new IpcRequest("warmup"), TimeSpan.FromMilliseconds(2000));
            Assert.IsTrue(warmupResp.Success, "Server warmup call must succeed");
            Interlocked.Exchange(ref serverProcessedCount, 0); // Reset count for the benchmark

            const int threadCount = 10;
            const int callsPerThread = 10;
            const int totalCalls = threadCount * callsPerThread;

            var allLatencies = new ConcurrentBag<double>();
            var failures = new ConcurrentBag<string>();
            var barrier = new Barrier(threadCount);

            var swTotal = Stopwatch.StartNew();
            var tasks = new Task[threadCount];

            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(() =>
                {
                    var client = new NamedPipeIpcClient(pipeName);
                    barrier.SignalAndWait(); // Synchronize all 10 threads to start hitting server simultaneously

                    for (int i = 0; i < callsPerThread; i++)
                    {
                        var swCall = Stopwatch.StartNew();
                        try
                        {
                            var resp = client.SendCommand(
                                new IpcRequest("ping") { Device = $"t{threadId}_c{i}" },
                                TimeSpan.FromMilliseconds(4000)
                            );
                            swCall.Stop();

                            if (resp.Success)
                            {
                                allLatencies.Add(swCall.Elapsed.TotalMilliseconds);
                            }
                            else
                            {
                                failures.Add($"Thread {threadId} Call {i} failed: {resp.Message}");
                            }
                        }
                        catch (Exception ex)
                        {
                            swCall.Stop();
                            failures.Add($"Thread {threadId} Call {i} exception: {ex.Message}");
                        }
                    }
                });
            }

            bool completed = Task.WaitAll(tasks, TimeSpan.FromSeconds(15));
            swTotal.Stop();

            Assert.IsTrue(completed, "Concurrent test timed out — possible server deadlock detected!");
            Assert.AreEqual(0, failures.Count, $"Expected 0 failures in concurrent burst, but got: {string.Join("; ", failures.Take(5))}");
            Assert.AreEqual(totalCalls, allLatencies.Count, $"Expected all {totalCalls} calls to succeed. Actual successes: {allLatencies.Count}");
            Assert.AreEqual(totalCalls, serverProcessedCount, $"Server should have processed all {totalCalls} requests");

            double avgLatency = allLatencies.Average();
            double p95Latency = allLatencies.OrderBy(x => x).ElementAt((int)(totalCalls * 0.95));

            Assert.IsTrue(avgLatency < 15.0, $"Average concurrent latency must be sub-15ms. Actual: {avgLatency:F2}ms (p95: {p95Latency:F2}ms, total time: {swTotal.ElapsedMilliseconds}ms)");
        }

        private void Test_Ipc_50_SimultaneousBurstClients_Stampede()
        {
            string pipeName = $"QAS_Stampede_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            int serverProcessedCount = 0;
            server.Start(req =>
            {
                Interlocked.Increment(ref serverProcessedCount);
                return Task.FromResult(IpcResponse.Ok($"Handled_{req.CommandType}"));
            });

            const int clientCount = 50;
            var tasks = new Task<IpcResponse>[clientCount];
            var sw = Stopwatch.StartNew();

            for (int i = 0; i < clientCount; i++)
            {
                int clientId = i;
                tasks[i] = Task.Run(async () =>
                {
                    var client = new NamedPipeIpcClient(pipeName);
                    return await client.SendCommandAsync(
                        new IpcRequest("ping") { Device = $"client_{clientId}" },
                        TimeSpan.FromMilliseconds(5000)
                    );
                });
            }

            Task.WaitAll(tasks, TimeSpan.FromSeconds(10));
            sw.Stop();

            int successful = tasks.Count(t => t.IsCompletedSuccessfully && t.Result.Success);
            Assert.AreEqual(clientCount, successful, $"All {clientCount} simultaneous burst clients must succeed without connection dropped. Successful: {successful}");
            Assert.AreEqual(clientCount, serverProcessedCount, $"Server must process all {clientCount} clients");
        }

        private void Test_Ipc_Throughput_SustainedBurst_HighLoad()
        {
            string pipeName = $"QAS_Sustained_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("OK")));

            var client = new NamedPipeIpcClient(pipeName);
            const int iterations = 150;
            var sw = Stopwatch.StartNew();

            for (int i = 0; i < iterations; i++)
            {
                var resp = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(1000));
                Assert.IsTrue(resp.Success, $"Iteration {i} failed: {resp.Message}");
            }
            sw.Stop();

            double opsPerSec = (iterations / sw.Elapsed.TotalSeconds);
            double avgMs = sw.Elapsed.TotalMilliseconds / iterations;

            Assert.IsTrue(avgMs < 10.0, $"Average latency under sustained load must be < 10ms. Actual: {avgMs:F2}ms ({opsPerSec:F0} ops/sec)");
        }

        #endregion

        #region Category 2: CLI Argument Parser Stress & Edge Cases

        private void Test_Cli_BizarreQuoteNesting_Tokens()
        {
            var parser = new CommandLineParser();

            // 1. Literal nested quotes in arguments array: switch --device "\"Speakers (Realtek)\""
            var cmd1 = parser.Parse(new[] { "switch", "--device", "\"Speakers (Realtek)\"" });
            Assert.IsTrue(cmd1 is SwitchDeviceCommand, "Should parse as SwitchDeviceCommand");
            var switchCmd1 = (SwitchDeviceCommand)cmd1;
            Assert.IsTrue(switchCmd1.Device.Contains("Speakers (Realtek)"), "Device name must contain core text");

            // 2. Extra outer/nested quotes: volume --app "\"Spotify Audio\"" --level 50
            var cmd2 = parser.Parse(new[] { "volume", "--app", "\"Spotify Audio\"", "--level", "50" });
            Assert.IsTrue(cmd2 is VolumeLevelCommand, "Should parse as VolumeLevelCommand");
            var volCmd2 = (VolumeLevelCommand)cmd2;
            Assert.AreEqual(50, volCmd2.Level, "Level must be 50");
            Assert.IsTrue(volCmd2.AppName.Contains("Spotify Audio"), "AppName name must contain core text");

            // 3. Command line string parsing with quotes
            var cmd3 = parser.Parse("switch --device \"Speakers (Realtek High Definition Audio)\"");
            Assert.IsTrue(cmd3 is SwitchDeviceCommand, "Should parse quoted device name from raw command line");
            Assert.AreEqual("Speakers (Realtek High Definition Audio)", ((SwitchDeviceCommand)cmd3).Device);

            // 4. Command line string with single-word quote
            var cmd4 = parser.Parse("switch --profile \"Gaming\"");
            Assert.IsTrue(cmd4 is SwitchProfileCommand, "Should parse quoted profile name");
            Assert.AreEqual("Gaming", ((SwitchProfileCommand)cmd4).Profile);
        }

        private void Test_Cli_SpacesInDeviceProfileAndAppNames()
        {
            var parser = new CommandLineParser();

            // Device with multiple spaced segments
            var cmd1 = parser.Parse(new[] { "switch", "--device", "Realtek Digital Output (Optical) (Audio)" });
            Assert.IsTrue(cmd1 is SwitchDeviceCommand);
            Assert.AreEqual("Realtek Digital Output (Optical) (Audio)", ((SwitchDeviceCommand)cmd1).Device);

            // Profile with spaces
            var cmd2 = parser.Parse(new[] { "switch", "--profile", "Late Night Streaming & Discord" });
            Assert.IsTrue(cmd2 is SwitchProfileCommand);
            Assert.AreEqual("Late Night Streaming & Discord", ((SwitchProfileCommand)cmd2).Profile);

            // AppName with path and spaces
            var cmd3 = parser.Parse(new[] { "volume", "--app", "C:\\Program Files\\Spotify\\Spotify.exe", "--level", "65" });
            Assert.IsTrue(cmd3 is VolumeLevelCommand);
            var volCmd = (VolumeLevelCommand)cmd3;
            Assert.AreEqual("C:\\Program Files\\Spotify\\Spotify.exe", volCmd.AppName);
            Assert.AreEqual(65, volCmd.Level);
        }

        private void Test_Cli_ExtremeVolumeNumbers_BoundariesAndOverflows()
        {
            var parser = new CommandLineParser();

            // Level boundaries: 0 and 100 are valid
            var cmd0 = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "0" });
            Assert.IsTrue(cmd0 is VolumeLevelCommand && ((VolumeLevelCommand)cmd0).Level == 0);

            var cmd100 = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "100" });
            Assert.IsTrue(cmd100 is VolumeLevelCommand && ((VolumeLevelCommand)cmd100).Level == 100);

            // Level negative: invalid
            var cmdNeg = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "-1" });
            Assert.IsTrue(cmdNeg is InvalidCommand, "Negative level must be invalid");

            // Level over 100: invalid
            var cmdOver = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "101" });
            Assert.IsTrue(cmdOver is InvalidCommand, "Level > 100 must be invalid");

            // Extreme 64-bit integer overflow for level
            var cmdOverflow = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "99999999999999999999" });
            Assert.IsTrue(cmdOverflow is InvalidCommand, "Huge integer overflow for level must be invalid");

            // Extreme negative overflow for level
            var cmdUnderflow = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "-99999999999999999999" });
            Assert.IsTrue(cmdUnderflow is InvalidCommand, "Huge negative overflow for level must be invalid");

            // Step extreme numbers
            var cmdStepOverflow = parser.Parse(new[] { "volume", "--app", "Spotify", "--step", "99999999999999999999" });
            Assert.IsTrue(cmdStepOverflow is InvalidCommand, "Huge step overflow must be invalid");

            var cmdStepValidZero = parser.Parse(new[] { "volume", "--app", "Spotify", "--step", "+0" });
            Assert.IsTrue(cmdStepValidZero is VolumeStepCommand && ((VolumeStepCommand)cmdStepValidZero).Step == 0);

            var cmdStepValidNegative = parser.Parse(new[] { "volume", "--app", "Spotify", "--step", "-15" });
            Assert.IsTrue(cmdStepValidNegative is VolumeStepCommand && ((VolumeStepCommand)cmdStepValidNegative).Step == -15);
        }

        private void Test_Cli_MissingAndConflictingArguments()
        {
            var parser = new CommandLineParser();

            // Switch without options
            var s1 = parser.Parse(new[] { "switch" });
            Assert.IsTrue(s1 is InvalidCommand, "switch with no flags must be invalid");

            // Switch missing argument value
            var s2 = parser.Parse(new[] { "switch", "--device" });
            Assert.IsTrue(s2 is InvalidCommand, "switch --device with no value must be invalid");

            // Switch with both device and profile
            var s3 = parser.Parse(new[] { "switch", "--device", "Speakers", "--profile", "Gaming" });
            Assert.IsTrue(s3 is InvalidCommand, "switch with both --device and --profile must be invalid");

            // Mute with invalid action
            var m1 = parser.Parse(new[] { "mute", "--mic", "explode" });
            Assert.IsTrue(m1 is InvalidCommand, "mute --mic explode must be invalid");

            // Volume missing app
            var v1 = parser.Parse(new[] { "volume", "--level", "50" });
            Assert.IsTrue(v1 is InvalidCommand, "volume without --app must be invalid");

            // Volume missing level and step
            var v2 = parser.Parse(new[] { "volume", "--app", "Spotify" });
            Assert.IsTrue(v2 is InvalidCommand, "volume without --level or --step must be invalid");

            // Volume with both level and step
            var v3 = parser.Parse(new[] { "volume", "--app", "Spotify", "--level", "50", "--step", "+5" });
            Assert.IsTrue(v3 is InvalidCommand, "volume with both --level and --step must be invalid");
        }

        private void Test_Cli_FlagPrefixesAndCaseInsensitivityPermutations()
        {
            var parser = new CommandLineParser();

            // Forward slash flags: /d, /p, /a, /l, /s
            var cmd1 = parser.Parse(new[] { "switch", "/d", "Headphones" });
            Assert.IsTrue(cmd1 is SwitchDeviceCommand && ((SwitchDeviceCommand)cmd1).Device == "Headphones");

            var cmd2 = parser.Parse(new[] { "switch", "/p", "Work" });
            Assert.IsTrue(cmd2 is SwitchProfileCommand && ((SwitchProfileCommand)cmd2).Profile == "Work");

            var cmd3 = parser.Parse(new[] { "volume", "/a", "Chrome", "/l", "80" });
            Assert.IsTrue(cmd3 is VolumeLevelCommand && ((VolumeLevelCommand)cmd3).AppName == "Chrome" && ((VolumeLevelCommand)cmd3).Level == 80);

            // Case insensitivity
            var cmd4 = parser.Parse(new[] { "SWITCH", "--DEVICE", "Speakers" });
            Assert.IsTrue(cmd4 is SwitchDeviceCommand);

            var cmd5 = parser.Parse(new[] { "MUTE", "--MIC", "TOGGLE" });
            Assert.IsTrue(cmd5 is MuteMicCommand && ((MuteMicCommand)cmd5).Action == MuteAction.Toggle);

            var cmd6 = parser.Parse(new[] { "VOLUME", "--APP", "Spotify", "--STEP", "-5" });
            Assert.IsTrue(cmd6 is VolumeStepCommand && ((VolumeStepCommand)cmd6).Step == -5);
        }

        private void Test_Cli_RawCommandLineTokenization_Stress()
        {
            var parser = new CommandLineParser();

            // Multiple spaces between tokens
            var cmd1 = parser.Parse("switch     --device      \"Speakers (Realtek)\"");
            Assert.IsTrue(cmd1 is SwitchDeviceCommand);
            Assert.AreEqual("Speakers (Realtek)", ((SwitchDeviceCommand)cmd1).Device);

            // Empty raw string returns ShowFlyoutCommand
            var cmd2 = parser.Parse("    ");
            Assert.IsTrue(cmd2 is ShowFlyoutCommand);

            // Unknown verb
            var cmd3 = parser.Parse("nonexistent_verb --flag value");
            Assert.IsTrue(cmd3 is InvalidCommand);
        }

        #endregion

        #region Category 3: URI Scheme Parser Stress & Edge Cases

        private void Test_Uri_MalformedSchemes_Resilience()
        {
            var parser = new CommandLineParser();

            // Empty protocol paths
            Assert.IsTrue(parser.ParseUri("qas://") is InvalidCommand, "qas:// with no action must be invalid");
            Assert.IsTrue(parser.ParseUri("qas:///") is InvalidCommand, "qas:/// with no action must be invalid");
            Assert.IsTrue(parser.ParseUri("qas://///") is InvalidCommand, "qas:///// must be invalid");
            Assert.IsTrue(parser.ParseUri("qas:") is InvalidCommand, "qas: must be invalid");
            Assert.IsTrue(parser.ParseUri("qas:///invalid") is InvalidCommand, "qas:///invalid action must be invalid");
            Assert.IsTrue(parser.ParseUri("qas://unknown?cmd=foo") is InvalidCommand, "unknown URI action must be invalid");
            Assert.IsTrue(parser.ParseUri("qas://?device=Speakers") is InvalidCommand, "missing action before query must be invalid");
            Assert.IsTrue(parser.ParseUri("qas://?") is InvalidCommand, "question mark only must be invalid");
            Assert.IsTrue(parser.ParseUri("notqas://switch?device=Speakers") is InvalidCommand, "non-qas protocol must be invalid");
        }

        private void Test_Uri_QueryParameterPermutations_Invariance()
        {
            var parser = new CommandLineParser();

            // Order 1: level before app
            var cmd1 = parser.ParseUri("qas://volume?level=50&app=Spotify");
            Assert.IsTrue(cmd1 is VolumeLevelCommand);
            var v1 = (VolumeLevelCommand)cmd1;
            Assert.AreEqual("Spotify", v1.AppName);
            Assert.AreEqual(50, v1.Level);

            // Order 2: app before level
            var cmd2 = parser.ParseUri("qas://volume?app=Spotify&level=50");
            Assert.IsTrue(cmd2 is VolumeLevelCommand);
            var v2 = (VolumeLevelCommand)cmd2;
            Assert.AreEqual("Spotify", v2.AppName);
            Assert.AreEqual(50, v2.Level);

            // Step parameter permutation
            var cmd3 = parser.ParseUri("qas://volume?step=+5&app=Discord");
            var cmd4 = parser.ParseUri("qas://volume?app=Discord&step=+5");
            Assert.IsTrue(cmd3 is VolumeStepCommand && cmd4 is VolumeStepCommand);
            Assert.AreEqual(((VolumeStepCommand)cmd3).Step, ((VolumeStepCommand)cmd4).Step);
            Assert.AreEqual(((VolumeStepCommand)cmd3).AppName, ((VolumeStepCommand)cmd4).AppName);
        }

        private void Test_Uri_SpacesAndPercentEncoding()
        {
            var parser = new CommandLineParser();

            // Device with percent-encoded spaces and parentheses
            var cmd1 = parser.ParseUri("qas://switch?device=Speakers%20(Realtek%20Audio)");
            Assert.IsTrue(cmd1 is SwitchDeviceCommand);
            Assert.AreEqual("Speakers (Realtek Audio)", ((SwitchDeviceCommand)cmd1).Device);

            // Profile with percent-encoded spaces
            var cmd2 = parser.ParseUri("qas://switch?profile=Late%20Night%20Gaming");
            Assert.IsTrue(cmd2 is SwitchProfileCommand);
            Assert.AreEqual("Late Night Gaming", ((SwitchProfileCommand)cmd2).Profile);

            // AppName with percent encoding
            var cmd3 = parser.ParseUri("qas://volume?app=Google%20Chrome&level=75");
            Assert.IsTrue(cmd3 is VolumeLevelCommand);
            Assert.AreEqual("Google Chrome", ((VolumeLevelCommand)cmd3).AppName);
            Assert.AreEqual(75, ((VolumeLevelCommand)cmd3).Level);
        }

        private void Test_Uri_MissingAndConflictingParameters()
        {
            var parser = new CommandLineParser();

            // Switch missing both device and profile
            var cmd1 = parser.ParseUri("qas://switch");
            Assert.IsTrue(cmd1 is InvalidCommand, "qas://switch without parameters must be invalid");

            // Switch with both device and profile
            var cmd2 = parser.ParseUri("qas://switch?device=Speakers&profile=Gaming");
            Assert.IsTrue(cmd2 is InvalidCommand, "qas://switch with both device and profile must be invalid");

            // Volume missing app
            var cmd3 = parser.ParseUri("qas://volume?level=50");
            Assert.IsTrue(cmd3 is InvalidCommand, "qas://volume without app must be invalid");

            // Volume missing level/step
            var cmd4 = parser.ParseUri("qas://volume?app=Spotify");
            Assert.IsTrue(cmd4 is InvalidCommand, "qas://volume without level or step must be invalid");

            // Volume with both level and step
            var cmd5 = parser.ParseUri("qas://volume?app=Spotify&level=50&step=+5");
            Assert.IsTrue(cmd5 is InvalidCommand, "qas://volume with both level and step must be invalid");
        }

        private void Test_Uri_ExtremeVolumeNumbers_Validation()
        {
            var parser = new CommandLineParser();

            // Huge overflow level
            var cmd1 = parser.ParseUri("qas://volume?app=Spotify&level=99999999999999999999");
            Assert.IsTrue(cmd1 is InvalidCommand, "Huge level overflow must be invalid");

            // Negative level
            var cmd2 = parser.ParseUri("qas://volume?app=Spotify&level=-5");
            Assert.IsTrue(cmd2 is InvalidCommand, "Negative level must be invalid");

            // Level > 100
            var cmd3 = parser.ParseUri("qas://volume?app=Spotify&level=150");
            Assert.IsTrue(cmd3 is InvalidCommand, "Level > 100 must be invalid");

            // Non-numeric step
            var cmd4 = parser.ParseUri("qas://volume?app=Spotify&step=invalid_number");
            Assert.IsTrue(cmd4 is InvalidCommand, "Non-numeric step must be invalid");

            // Valid boundary levels 0 and 100
            var cmd5 = parser.ParseUri("qas://volume?app=Spotify&level=0");
            Assert.IsTrue(cmd5 is VolumeLevelCommand && ((VolumeLevelCommand)cmd5).Level == 0);

            var cmd6 = parser.ParseUri("qas://volume?app=Spotify&level=100");
            Assert.IsTrue(cmd6 is VolumeLevelCommand && ((VolumeLevelCommand)cmd6).Level == 100);
        }

        #endregion

        #region Category 4: Abnormal Disconnection & Reconnection Resilience

        private void Test_Ipc_AbnormalDisconnect_ZeroBytes_ServerRemainsHealthy()
        {
            string pipeName = $"QAS_AbnormalZero_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("OK")));

            // Client 1 connects and immediately aborts/disposes without writing any bytes
            using (var abortClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                abortClient.Connect(2000);
                abortClient.Dispose(); // Abrupt disconnect
            }

            // Immediately follow up with a legitimate client to verify server accept loop did not crash or hang
            var legitClient = new NamedPipeIpcClient(pipeName);
            var response = legitClient.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));

            Assert.IsTrue(response.Success, $"Legitimate client must succeed after zero-byte abort. Error: {response.Message}");
        }

        private void Test_Ipc_AbnormalDisconnect_PartialJson_ServerRemainsHealthy()
        {
            string pipeName = $"QAS_AbnormalPartial_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("OK")));

            // Client writes partial incomplete JSON then violently closes stream
            using (var brokenClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                brokenClient.Connect(2000);
                byte[] partialBytes = Encoding.UTF8.GetBytes("{\"CommandType\":\"swi");
                brokenClient.Write(partialBytes, 0, partialBytes.Length);
                brokenClient.Flush();
                brokenClient.Dispose(); // Violent disconnect mid-line
            }

            // Server must accept next client cleanly
            var legitClient = new NamedPipeIpcClient(pipeName);
            var response = legitClient.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));

            Assert.IsTrue(response.Success, $"Legitimate client must succeed after partial-JSON abort. Error: {response.Message}");
        }

        private void Test_Ipc_AbnormalDisconnect_ClientDropsBeforeReadingResponse()
        {
            string pipeName = $"QAS_AbnormalDrop_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("ResponseFromHandler")));

            // Client sends full valid request, but closes pipe before reading server's response
            var dropClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            dropClient.Connect(2000);
            var writer = new StreamWriter(dropClient, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            writer.WriteLine("{\"CommandType\":\"ping\"}");
            writer.Dispose();
            dropClient.Dispose(); // Drop connection before reading response

            Thread.Sleep(50); // Let server handle client disconnection

            // Verify server did not stall in WaitForPipeDrain and accepts new client
            var legitClient = new NamedPipeIpcClient(pipeName);
            var response = legitClient.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));

            Assert.IsTrue(response.Success, "Server must remain responsive after client dropped before reading response");
        }

        private void Test_Ipc_RapidConnectDisconnectTorture_50Cycles()
        {
            string pipeName = $"QAS_Torture_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("OK")));

            // Execute 50 rapid connection-disconnect cycles
            for (int i = 0; i < 50; i++)
            {
                using var clientStream = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                clientStream.Connect(1000);
                // Immediately dispose
                clientStream.Dispose();
            }

            // Immediately verify server responsiveness
            var legitClient = new NamedPipeIpcClient(pipeName);
            var response = legitClient.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));

            Assert.IsTrue(response.Success, "Server must survive 50 rapid connect/disconnect torture cycles");
        }

        private void Test_Ipc_HugePayloadGarbage_Resilience()
        {
            string pipeName = $"QAS_Garbage_{Guid.NewGuid():N}";
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => Task.FromResult(IpcResponse.Ok("OK")));

            // Send 64KB of garbage non-JSON data followed by newline
            using (var garbageClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                garbageClient.Connect(2000);
                using var writer = new StreamWriter(garbageClient, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                using var reader = new StreamReader(garbageClient, Encoding.UTF8, false, 1024, leaveOpen: true);

                string garbage = new string('X', 65536);
                writer.WriteLine(garbage);

                string? respJson = reader.ReadLine();
                Assert.NotNull(respJson, "Server should return an error response for malformed JSON, not drop connection");
                Assert.IsTrue(respJson!.Contains("Invalid JSON") || respJson.Contains("false"), "Server should indicate failure");
            }

            // Verify server still works normally
            var legitClient = new NamedPipeIpcClient(pipeName);
            var response = legitClient.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));
            Assert.IsTrue(response.Success, "Server must continue functioning normally after garbage payload");
        }

        #endregion

        #region Category 5: Secondary Process Turnaround Latency Verification

        private void Test_Ipc_DispatchTurnaroundLatency_StrictlySub50ms()
        {
            string pipeName = $"QAS_Latency_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo("dev-1", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));

            var handler = new IpcCommandHandler(mockDeviceService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            var client = new NamedPipeIpcClient(pipeName);

            // Warm-up call
            var warmUp = client.SendCommand(new IpcRequest("ping"), TimeSpan.FromMilliseconds(2000));
            Assert.IsTrue(warmUp.Success);

            // Measure 20 consecutive end-to-end command turnaround latencies
            var turnaroundTimes = new List<double>();
            for (int i = 0; i < 20; i++)
            {
                var sw = Stopwatch.StartNew();
                var resp = client.SendCommand(new IpcRequest("switch") { Device = "Speakers" }, TimeSpan.FromMilliseconds(2000));
                sw.Stop();

                Assert.IsTrue(resp.Success, $"Turnaround dispatch #{i} failed: {resp.Message}");
                turnaroundTimes.Add(sw.Elapsed.TotalMilliseconds);
            }

            double avgMs = turnaroundTimes.Average();
            double maxMs = turnaroundTimes.Max();

            // Strict contract: turnaround is strictly under 150ms and well under 50ms
            Assert.IsTrue(avgMs < 15.0, $"Average dispatch turnaround must be < 15ms. Actual: {avgMs:F2}ms");
            Assert.IsTrue(maxMs < 50.0, $"Max dispatch turnaround must be strictly < 50ms (well under 150ms limit). Actual max: {maxMs:F2}ms");
        }

        private void Test_Ipc_EndToEndSecondaryDispatch_FullPipelineTurnaround()
        {
            // Simulate the exact code executed in App.xaml.cs ExecuteSecondaryInstanceFastPath:
            // 1. Parse CLI arguments
            // 2. Map CliCommand to IpcRequest
            // 3. Send over NamedPipeIpcClient
            // 4. Receive and parse IpcResponse
            string pipeName = $"QAS_FastPath_{Guid.NewGuid():N}";
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo("dev-1", "Headphones", "Headphones", EDataFlow.eRender, DeviceState.Active, false, false, 0.8f, false, false, null, null));

            var handler = new IpcCommandHandler(mockDeviceService);
            using var server = new NamedPipeIpcServer(pipeName);
            server.Start(req => handler.HandleAsync(req));

            string[] cliArgs = new[] { "switch", "--device", "Headphones" };

            // Warm up
            var parser = new CommandLineParser();
            var cmd = parser.Parse(cliArgs);
            var req = cmd.ToIpcRequest();
            var client = new NamedPipeIpcClient(pipeName);
            client.SendCommand(req, TimeSpan.FromMilliseconds(2000));

            // Benchmark 10 simulated fast-path secondary invocations
            var durations = new List<double>();
            for (int i = 0; i < 10; i++)
            {
                var sw = Stopwatch.StartNew();

                var parsedCommand = parser.Parse(cliArgs);
                var ipcRequest = parsedCommand.ToIpcRequest();
                var ipcResponse = client.SendCommand(ipcRequest, TimeSpan.FromMilliseconds(1000));

                sw.Stop();
                Assert.IsTrue(ipcResponse.Success);
                durations.Add(sw.Elapsed.TotalMilliseconds);
            }

            double avgDuration = durations.Average();
            double maxDuration = durations.Max();

            Assert.IsTrue(avgDuration < 20.0, $"Simulated secondary instance fast-path turnaround average must be < 20ms. Actual: {avgDuration:F2}ms");
            Assert.IsTrue(maxDuration < 50.0, $"Simulated secondary instance fast-path max turnaround must be < 50ms (limit 150ms). Actual max: {maxDuration:F2}ms");
        }

        private void Test_Ipc_FullCommandHandler_ExecutionDurations_AccurateMetrics()
        {
            var mockDeviceService = new MockAudioDeviceService();
            mockDeviceService.AddDevice(new AudioDeviceInfo("dev-speakers", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active, false, false, 0.5f, false, false, null, null));

            var handler = new IpcCommandHandler(mockDeviceService);

            // Execute switch
            var req = new IpcRequest("switch") { Device = "Speakers" };
            var resp = handler.HandleAsync(req).GetAwaiter().GetResult();

            Assert.IsTrue(resp.Success);
            Assert.IsTrue(resp.ExecutionDurationMs >= 0, "ExecutionDurationMs must be non-negative");
            Assert.IsTrue(resp.ExecutionDurationMs < 100, $"Handler execution duration should be fast (<100ms). Actual: {resp.ExecutionDurationMs}ms");
        }

        #endregion
    }
}
