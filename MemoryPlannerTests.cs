using System;

namespace QidongqiPortable
{
    internal static class MemoryPlannerTests
    {
        private static void Check(bool value, string label)
        {
            if (!value) throw new Exception(label);
        }

        public static void Main()
        {
            int low = MemoryPlanner.SuggestMb(4096, 2400, 0);
            int high = MemoryPlanner.SuggestMb(98304, 65000, 400);
            int constrained = MemoryPlanner.SuggestMb(8192, 1100, 300);
            Check(low >= 1024 && low <= 2400, "4 GB computer");
            Check(high > low && high <= 16384, "modded high-memory computer");
            Check(constrained == 1024, "low available memory");
            Check(MemoryPlanner.CustomMaximumMb(8192) == 7680, "manual maximum");
            Console.WriteLine("MEMORY_PLANNER_TEST_OK " + low + " " + high + " " + constrained);
        }
    }
}
