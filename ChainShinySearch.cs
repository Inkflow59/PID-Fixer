using PKHeX.Core;

namespace PIDFixer;

/// <summary>
/// Génération 4 : chromatique en chaîne du Poké Radar (Diamant/Perle/Platine).
/// Le PID est entièrement dérivé de 15 appels RNG précédant les IVs, voir <see cref="MethodFinder.IsChainShinyValid{T}"/>.
/// </summary>
public static class ChainShinySearch
{
    private const int ChunkBits = 20;
    private const int ChunkCount = 1 << (32 - ChunkBits);
    private const int MaxDistance = 14;

    /// <summary>PID chromatique en chaîne pour une graine donnée (état juste avant le premier appel d'IV).</summary>
    public static uint GetPID(uint seed, ushort tid, ushort sid)
    {
        uint s = seed;
        uint low = 0;
        for (int i = 15; i >= 3; i--)
        {
            low |= ((s >> 16) & 1) << i;
            s = LCRNG.Prev(s);
        }
        uint hi3 = (s >> 16) & 7;
        uint lo3 = (LCRNG.Prev(s) >> 16) & 7;
        low |= lo3;
        uint high = ((low ^ tid ^ sid) & 0xFFF8) | hi3;
        return (high << 16) | low;
    }

    public static IEnumerable<(uint Pid, uint Iv30, int Distance)> Search(PKM pk, uint abilityParity)
    {
        uint nature = (uint)pk.Nature;
        byte ratio = pk.PersonalInfo.Gender;
        byte gender = pk.Gender;
        ushort tid = pk.TID16, sid = pk.SID16;
        uint target = pk.GetIVs();

        var results = new List<(uint, uint, int)>();
        var gate = new object();
        Parallel.For(0, ChunkCount, chunk =>
        {
            var local = new List<(uint, uint, int)>();
            uint start = (uint)chunk << ChunkBits;
            for (uint i = 0; i < (1u << ChunkBits); i++)
            {
                uint seed = start + i;
                uint s1 = LCRNG.Next(seed);
                uint s2 = LCRNG.Next(s1);
                uint iv1 = (s1 >> 16) & 0x7FFF, iv2 = (s2 >> 16) & 0x7FFF;
                uint iv30 = iv1 | (iv2 << 15);
                int dist = Distance(iv30, target);
                if (dist > MaxDistance)
                    continue;

                uint pid = GetPID(seed, tid, sid);
                if ((pid & 1) != abilityParity || pid % 25 != nature)
                    continue;
                if (EntityGender.GetFromPIDAndRatio(pid, ratio) != gender)
                    continue;
                local.Add((pid, iv30, dist));
            }
            if (local.Count == 0)
                return;
            lock (gate)
                results.AddRange(local);
        });
        return results.OrderBy(z => z.Item3).Select(z => (z.Item1, z.Item2, z.Item3));
    }

    private static int Distance(uint a, uint b)
    {
        int sum = 0;
        for (int shift = 0; shift < 30; shift += 5)
            sum += Math.Abs((int)((a >> shift) & 0x1F) - (int)((b >> shift) & 0x1F));
        return sum;
    }
}
