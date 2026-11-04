using System;
using System.Collections.Generic;

namespace QuickAudioSwitcher.Tests.Harness
{
    public class AssertionException : Exception
    {
        public object? Expected { get; }
        public object? Actual { get; }

        public AssertionException(string message, object? expected = null, object? actual = null) 
            : base(message)
        {
            Expected = expected;
            Actual = actual;
        }
    }

    public static class Assert
    {
        public static void AreEqual<T>(T expected, T actual, string? message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new AssertionException(
                    message ?? $"Expected: {expected}, Actual: {actual}", 
                    expected, actual);
            }
        }

        public static void AreNotEqual<T>(T notExpected, T actual, string? message = null)
        {
            if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            {
                throw new AssertionException(
                    message ?? $"Did not expect: {notExpected}, but was: {actual}", 
                    $"not {notExpected}", actual);
            }
        }

        public static void AreApproximatelyEqual(float expected, float actual, float tolerance = 1e-4f, string? message = null)
        {
            if (Math.Abs(expected - actual) > tolerance)
            {
                throw new AssertionException(
                    message ?? $"Expected: ~{expected} (±{tolerance}), Actual: {actual}", 
                    expected, actual);
            }
        }

        public static void AreApproximatelyEqual(double expected, double actual, double tolerance = 1e-4, string? message = null)
        {
            if (Math.Abs(expected - actual) > tolerance)
            {
                throw new AssertionException(
                    message ?? $"Expected: ~{expected} (±{tolerance}), Actual: {actual}", 
                    expected, actual);
            }
        }

        public static void IsTrue(bool condition, string? message = null)
        {
            if (!condition)
            {
                throw new AssertionException(message ?? "Expected condition to be True, but was False", true, false);
            }
        }

        public static void IsFalse(bool condition, string? message = null)
        {
            if (condition)
            {
                throw new AssertionException(message ?? "Expected condition to be False, but was True", false, true);
            }
        }

        public static void InRange<T>(T actual, T min, T max, string? message = null) where T : IComparable<T>
        {
            if (actual.CompareTo(min) < 0 || actual.CompareTo(max) > 0)
            {
                throw new AssertionException(
                    message ?? $"Expected value in range [{min}..{max}], but actual was {actual}", 
                    $"[{min}..{max}]", actual);
            }
        }

        public static void NotNull(object? obj, string? message = null)
        {
            if (obj is null)
            {
                throw new AssertionException(message ?? "Expected non-null object, but was null", "non-null", "null");
            }
        }

        public static void IsNull(object? obj, string? message = null)
        {
            if (obj is not null)
            {
                throw new AssertionException(message ?? $"Expected null object, but was {obj}", "null", obj);
            }
        }

        public static TException Throws<TException>(Action action, string? message = null) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException ex)
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new AssertionException(
                    message ?? $"Expected exception of type {typeof(TException).Name}, but caught {ex.GetType().Name}: {ex.Message}",
                    typeof(TException).Name, ex.GetType().Name);
            }

            throw new AssertionException(
                message ?? $"Expected exception of type {typeof(TException).Name}, but no exception was thrown.",
                typeof(TException).Name, "None");
        }

        public static void Fail(string message)
        {
            throw new AssertionException(message);
        }
    }
}
