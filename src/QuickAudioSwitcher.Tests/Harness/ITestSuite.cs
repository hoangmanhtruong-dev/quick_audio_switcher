using System;
using System.Collections.Generic;

namespace QuickAudioSwitcher.Tests.Harness
{
    public interface ITestSuite
    {
        string Name { get; }
        int Tier { get; } // 1: Feature Coverage, 2: Boundary/Edge, 3: Cross-Feature, 4: Real-World
        void RegisterTests(TestRegistry registry);
    }

    public class TestRegistry
    {
        private readonly List<TestCase> _tests = [];
        public IReadOnlyList<TestCase> Tests => _tests;

        public void Add(string testName, Action testAction)
        {
            _tests.Add(new TestCase(testName, testAction));
        }
    }

    public record TestCase(string Name, Action Action);

    public record TestResult(
        string SuiteName,
        string TestName,
        bool Passed,
        TimeSpan Duration,
        string? ErrorMessage,
        string? StackTrace
    );
}
