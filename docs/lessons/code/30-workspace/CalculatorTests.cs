using System;
using System.Collections.Generic;

namespace Workspace;

/// <summary>Egyszerű, külső keretrendszer nélküli tesztek a Calculator osztályhoz.</summary>
public static class CalculatorTests
{
    private const double Epsilon = 1e-9;

    /// <summary>
    /// Lefuttatja a Calculator összes metódusának tesztjeit.
    /// Ha legalább egy teszt elbukik, InvalidOperationException-t dob, amely felsorolja a hibás teszteket.
    /// </summary>
    public static void RunAll()
    {
        var failures = new List<string>();

        RunTest(nameof(Add_PositiveNumbers), Add_PositiveNumbers, failures);
        RunTest(nameof(Add_NegativeAndZero), Add_NegativeAndZero, failures);
        RunTest(nameof(Subtract_BasicCases), Subtract_BasicCases, failures);
        RunTest(nameof(Divide_NormalValues), Divide_NormalValues, failures);
        RunTest(nameof(Divide_ByZero_ReturnsInfinity), Divide_ByZero_ReturnsInfinity, failures);
        RunTest(nameof(Factorial_SmallValues), Factorial_SmallValues, failures);
        RunTest(nameof(Factorial_ZeroAndNegative_ReturnOne), Factorial_ZeroAndNegative_ReturnOne, failures);
        RunTest(nameof(CalculatePi_RoundedToFiveDecimals), CalculatePi_RoundedToFiveDecimals, failures);

        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                $"{failures.Count} teszt elbukott:\n" + string.Join("\n", failures));
        }

        Console.WriteLine("Minden Calculator teszt sikeres.");
    }

    private static void RunTest(string name, Action test, List<string> failures)
    {
        try
        {
            test();
            Console.WriteLine($"[OK]   {name}");
        }
        catch (Exception ex)
        {
            failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void AssertEqual(int expected, int actual)
    {
        if (expected != actual)
        {
            throw new InvalidOperationException($"várt: {expected}, kapott: {actual}");
        }
    }

    private static void AssertEqual(long expected, long actual)
    {
        if (expected != actual)
        {
            throw new InvalidOperationException($"várt: {expected}, kapott: {actual}");
        }
    }

    private static void AssertEqual(double expected, double actual, double tolerance)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new InvalidOperationException($"várt: {expected}, kapott: {actual}");
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Add_PositiveNumbers()
    {
        AssertEqual(5, Calculator.Add(2, 3));
        AssertEqual(0, Calculator.Add(0, 0));
    }

    private static void Add_NegativeAndZero()
    {
        AssertEqual(-5, Calculator.Add(-2, -3));
        AssertEqual(-1, Calculator.Add(-4, 3));
        AssertEqual(7, Calculator.Add(7, 0));
    }

    private static void Subtract_BasicCases()
    {
        AssertEqual(-1, Calculator.Subtract(2, 3));
        AssertEqual(5, Calculator.Subtract(8, 3));
        AssertEqual(0, Calculator.Subtract(4, 4));
    }

    private static void Divide_NormalValues()
    {
        AssertEqual(2.5, Calculator.Divide(5, 2), Epsilon);
        AssertEqual(-0.5, Calculator.Divide(-1, 2), Epsilon);
    }

    private static void Divide_ByZero_ReturnsInfinity()
    {
        AssertTrue(double.IsPositiveInfinity(Calculator.Divide(1, 0)), "1 / 0 pozitív végtelen kellene legyen");
        AssertTrue(double.IsNaN(Calculator.Divide(0, 0)), "0 / 0 NaN kellene legyen");
    }

    private static void Factorial_SmallValues()
    {
        AssertEqual(1L, Calculator.Factorial(1));
        AssertEqual(2L, Calculator.Factorial(2));
        AssertEqual(6L, Calculator.Factorial(3));
        AssertEqual(120L, Calculator.Factorial(5));
        AssertEqual(3628800L, Calculator.Factorial(10));
    }

    private static void Factorial_ZeroAndNegative_ReturnOne()
    {
        AssertEqual(1L, Calculator.Factorial(0));
        AssertEqual(1L, Calculator.Factorial(-3));
    }

    private static void CalculatePi_RoundedToFiveDecimals()
    {
        double pi = Calculator.CalculatePi();

        AssertEqual(3.14159, pi, Epsilon);
        AssertEqual(Math.Round(pi, 5), pi, 0.0);
    }
}
