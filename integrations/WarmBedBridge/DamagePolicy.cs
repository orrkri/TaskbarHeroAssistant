namespace TbhHelper
{
    internal static class DamagePolicy
    {
        // Class ids in 1.4.2 are 1..6. Ignore unassigned, missed and zero damage.
        internal static int HeroKey(int classId, bool landed, float received)
        {
            return classId >= 1 && classId <= 6 && landed && received > 0 && !float.IsInfinity(received)
                ? classId * 100 + 1 : 0;
        }
    }
}
