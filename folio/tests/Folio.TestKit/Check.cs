using Folio.Domain.Common;

namespace Folio.TestKit;

/// <summary>
/// Minimal assertion runner. Every check has a name, so a failing run reads like a
/// specification. Ported 1:1 to xUnit facts when a test framework is introduced.
/// </summary>
public static class Check
{
    private static int _pass;
    private static int _fail;

    public static void Suite(string name) => Console.WriteLine($"\n=== {name} ===");

    public static void Section(string name) => Console.WriteLine($"\n— {name}");

    public static void True(bool condition, string name)
    {
        if (condition)
        {
            _pass++;
            Console.WriteLine($"  ok  {name}");
        }
        else
        {
            _fail++;
            Console.WriteLine($"  FAIL {name}");
        }
    }

    public static void Ok(Result result, string name) =>
        True(result.IsSuccess, result.IsSuccess ? name : $"{name} [unexpected: {result.Error.Code}]");

    public static void Fails(Result result, string expectedCode, string name)
    {
        var got = result.IsFailure ? result.Error.Code : "success";
        True(result.IsFailure && result.Error.Code == expectedCode,
            got == expectedCode ? name : $"{name} [expected {expectedCode}, got {got}]");
    }

    public static void Throws<TException>(Action action, string name) where TException : Exception
    {
        try
        {
            action();
            True(false, $"{name} [no exception thrown]");
        }
        catch (TException)
        {
            True(true, name);
        }
        catch (Exception ex)
        {
            True(false, $"{name} [expected {typeof(TException).Name}, got {ex.GetType().Name}]");
        }
    }

    /// <summary>
    /// Whether two computed numbers are the same, for a check about one. A score is a sum of
    /// weighted doubles, and exact equality on those holds until a weight changes to a value
    /// binary fractions cannot spell.
    /// </summary>
    public static bool Near(double actual, double expected) => Math.Abs(actual - expected) < 1e-9;

    public static int Exit()
    {
        Console.WriteLine($"\n{_pass} passed, {_fail} failed");
        return _fail == 0 ? 0 : 1;
    }
}
