using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace QuickAudioSwitcher.Tests.Harness
{
    public class TestRunner
    {
        private readonly List<TestResult> _results = [];

        public int RunSuites(IEnumerable<ITestSuite> suites, string? filter = null, int? targetTier = null)
        {
            var stopwatch = Stopwatch.StartNew();
            _results.Clear();

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("================================================================================");
            Console.WriteLine(" Quick Audio Switcher — Automated Test Runner");
            Console.WriteLine("================================================================================");
            Console.ResetColor();

            var filteredSuites = suites
                .Where(s => targetTier is null || s.Tier == targetTier)
                .OrderBy(s => s.Tier)
                .ThenBy(s => s.Name)
                .ToList();

            foreach (var suite in filteredSuites)
            {
                var registry = new TestRegistry();
                suite.RegisterTests(registry);

                var tests = registry.Tests
                    .Where(t => string.IsNullOrEmpty(filter) ||
                                t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                suite.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (tests.Count == 0) continue;

                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.WriteLine($"[Tier {suite.Tier}] Suite: {suite.Name} ({tests.Count} tests)");
                Console.ResetColor();

                foreach (var test in tests)
                {
                    var testSw = Stopwatch.StartNew();
                    try
                    {
                        test.Action();
                        testSw.Stop();
                        _results.Add(new TestResult(suite.Name, test.Name, true, testSw.Elapsed, null, null));

                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.Write("  [PASS] ");
                        Console.ResetColor();
                        Console.WriteLine($"{test.Name} ({testSw.Elapsed.TotalMilliseconds:F2} ms)");
                    }
                    catch (AssertionException ex)
                    {
                        testSw.Stop();
                        _results.Add(new TestResult(suite.Name, test.Name, false, testSw.Elapsed, ex.Message, ex.StackTrace));

                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.Write("  [FAIL] ");
                        Console.ResetColor();
                        Console.WriteLine($"{test.Name} ({testSw.Elapsed.TotalMilliseconds:F2} ms)");
                        Console.ForegroundColor = ConsoleColor.DarkRed;
                        Console.WriteLine($"         Reason: {ex.Message}");
                        Console.ResetColor();
                    }
                    catch (Exception ex)
                    {
                        testSw.Stop();
                        _results.Add(new TestResult(suite.Name, test.Name, false, testSw.Elapsed, ex.Message, ex.StackTrace));

                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.Write("  [ERROR] ");
                        Console.ResetColor();
                        Console.WriteLine($"{test.Name} ({testSw.Elapsed.TotalMilliseconds:F2} ms)");
                        Console.ForegroundColor = ConsoleColor.DarkRed;
                        Console.WriteLine($"          Exception: {ex.GetType().Name}: {ex.Message}");
                        Console.ResetColor();
                    }
                }
            }

            stopwatch.Stop();
            PrintSummary(stopwatch.Elapsed);

            int failedCount = _results.Count(r => !r.Passed);
            return failedCount == 0 ? 0 : 1;
        }

        private void PrintSummary(TimeSpan totalDuration)
        {
            int total = _results.Count;
            int passed = _results.Count(r => r.Passed);
            int failed = _results.Count(r => !r.Passed);

            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("================================================================================");
            Console.WriteLine(" Test Execution Summary");
            Console.WriteLine("================================================================================");
            Console.ResetColor();

            Console.Write(" Total: ");
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write($"{total,3}");
            Console.ResetColor();

            Console.Write(" | Passed: ");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.Write($"{passed,3}");
            Console.ResetColor();

            Console.Write(" | Failed: ");
            Console.ForegroundColor = failed > 0 ? ConsoleColor.Red : ConsoleColor.Green;
            Console.Write($"{failed,3}");
            Console.ResetColor();

            Console.WriteLine($" | Duration: {totalDuration.TotalMilliseconds:F1} ms");

            if (failed > 0)
            {
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("--- FAILED TESTS DETAIL ---");
                foreach (var fail in _results.Where(r => !r.Passed))
                {
                    Console.WriteLine($"• [{fail.SuiteName}] {fail.TestName}:");
                    Console.WriteLine($"  {fail.ErrorMessage}");
                }
                Console.ResetColor();
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("STATUS: FAILED");
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("STATUS: ALL TESTS PASSED");
                Console.ResetColor();
            }
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("================================================================================");
            Console.ResetColor();
        }
    }
}
