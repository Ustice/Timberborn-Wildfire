namespace Wildfire.Core;

internal static class CycleMath
{
    internal static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
