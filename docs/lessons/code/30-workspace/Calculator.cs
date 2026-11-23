using System;

namespace Workspace;

/// <summary>Egyszerű számológép.</summary>
public static class Calculator
{
    public static int Add(int a, int b) => a + b;

    public static int Subtract(int a, int b) => a - b;

    public static double Divide(double a, double b) => a / b;

    public static long Factorial(int n) => n <= 1 ? 1 : n * Factorial(n - 1);

    /// <summary>
    /// Pí kiszámítása Machin-formulával: π = 16·arctan(1/5) − 4·arctan(1/239),
    /// ahol az arctan értékét a Taylor-sorfejtésével számoljuk.
    /// Az eredményt 5 tizedesjegyre kerekítve adja vissza.
    /// </summary>
    public static double CalculatePi()
    {
        double pi = 16.0 * ArctanInverse(5) - 4.0 * ArctanInverse(239);
        return Math.Round(pi, 5);
    }

    /// <summary>arctan(1/x) Taylor-sora: Σ (−1)^k / ((2k+1)·x^(2k+1)), x > 1 esetén.</summary>
    private static double ArctanInverse(int x)
    {
        double sum = 0.0;
        double power = 1.0 / x;          // x^-(2k+1)
        double xSquared = (double)x * x;
        for (int k = 0; ; k++)
        {
            double term = power / (2 * k + 1);
            sum += (k % 2 == 0) ? term : -term;
            if (term < 1e-18)
            {
                break;
            }
            power /= xSquared;
        }
        return sum;
    }
}
