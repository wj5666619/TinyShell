using System;

namespace System.Runtime.CompilerServices
{
    /// <summary>.NET Framework 没有这个类型，record / init 需要它。手工补一个空壳。</summary>
    internal static class IsExternalInit
    {
    }
}

namespace TinyShell
{
    internal static class Compat
    {
        public static int Clamp(int value, int min, int max) =>
            value < min ? min : value > max ? max : value;

        public static double Clamp(double value, double min, double max) =>
            value < min ? min : value > max ? max : value;
    }
}
