namespace FarmAgent.Tests;

/// <summary>
/// A deliberately tiny stand-in for xUnit/NUnit. Real projects should just
/// use xUnit (`dotnet add package xunit` + `dotnet test`) - it's the
/// standard for a reason. This hand-rolled version exists only because this
/// project's whole point is "zero external dependencies, understand every
/// layer," and writing a five-minute reflection-based runner is itself a
/// decent way to learn what a test framework is actually doing for you:
/// discovering methods by attribute, invoking them, and catching exceptions
/// as failures.
///
/// If you add other tools/packages to this project later, swap this out for
/// real xUnit - just don't feel you have to keep it "pure" once the
/// educational value of doing it by hand runs out.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class FactAttribute : Attribute;

public class AssertionException(string message) : Exception(message);

public static class Assert
{
    public static void Equal<T>(T expected, T actual, string? because = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException(
                $"Expected <{expected}> but got <{actual}>.{(because is null ? "" : " " + because)}");
        }
    }

    public static void True(bool condition, string? because = null)
    {
        if (!condition) throw new AssertionException($"Expected condition to be true.{(because is null ? "" : " " + because)}");
    }

    public static void Contains(string substring, string actual, string? because = null)
    {
        if (!actual.Contains(substring, StringComparison.Ordinal))
        {
            throw new AssertionException($"Expected '{actual}' to contain '{substring}'.{(because is null ? "" : " " + because)}");
        }
    }

    public static void Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"Expected {typeof(TException).Name} but got {ex.GetType().Name}.");
        }
        throw new AssertionException($"Expected {typeof(TException).Name} but no exception was thrown.");
    }
}
