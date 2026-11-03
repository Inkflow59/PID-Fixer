using PKHeX.Core;

namespace PIDFixer;

public enum FixStatus
{
    /// <summary>Aucun problème de corrélation PID détecté.</summary>
    NothingToFix,
    /// <summary>PID/IVs recalculés et appliqués.</summary>
    Fixed,
    /// <summary>Type de rencontre non géré (PID fixe, Colosseum/XD, Channel…).</summary>
    Unsupported,
    /// <summary>Aucun couple PID/IVs valide trouvé.</summary>
    NoSolution,
}

public readonly record struct FixResult(FixStatus Status, string Message, PKM? Result = null, string Method = "", bool FullyValid = true);

/// <summary>
/// Cherche un PID + IVs cohérents (méthodes LCRNG 1/2/4) pour la rencontre détectée par PKHeX,
/// en conservant nature, genre, talent, chromatisme (et forme d'Unown / évolution de Chenipotte)
/// et en restant au plus près des IVs d'origine.
/// </summary>
public static class PidFixer
{
    private readonly record struct Candidate(uint Pid, uint Iv30, int Distance, PIDType Type);

    private const int ChunkBits = 20;
    private const int ChunkCount = 1 << (32 - ChunkBits);
    private const int MaxVerified = 400;

    /// <summary>
    /// Analyzes <paramref name="source"/> and, if it has a PID correlation error, returns a fixed copy in <see cref="FixResult.Result"/>.
    /// The source entity is never modified.
    /// </summary>
    public static FixResult TryFix(PKM source)
    {
        if (source.Format < 3)
            return new(FixStatus.Unsupported, Loc.Get("unsupported_format"));

        var pk = source.Clone();
        var la = new LegalityAnalysis(pk);
        if (!la.HasResult(LegalityCheckResultCode.PIDTypeMismatch))
            return new(FixStatus.NothingToFix, Loc.Get("nothing"));

        var name = SpeciesName.GetSpeciesName(pk.Species, Loc.SpeciesLanguage);
        var first = pk is PK3 or PK4
            ? TryFixLcrng(pk, la)
            : new FixResult(FixStatus.Unsupported, Loc.Get("unsupported_method", name));
        if (first.Status == FixStatus.Fixed)
            return first;

        // Fallback: let the encounter generate a valid correlation itself.
        if (EncounterRegen.TryRegen(pk, la.EncounterOriginal, out var valid))
            return new(FixStatus.Fixed, valid ? "" : Loc.Get("other_warnings"), pk, Loc.Get("regenerated"), valid);

        return pk is PK3 or PK4
            ? first
            : new(FixStatus.NoSolution, Loc.Get("regen_fail", name, la.EncounterOriginal.GetType().Name));
    }

    private static FixResult TryFixLcrng(PKM pk, LegalityAnalysis la)
    {
        bool g3 = pk is PK3;

        if (la.EncounterOriginal is not IRandomCorrelation rc)
            return new(FixStatus.Unsupported, Loc.Get("no_correlation"));

        bool unown = g3 && pk.Species == (ushort)Species.Unown;
        PIDType[] order = !g3
            ? [PIDType.Method_1, PIDType.Pokewalker, PIDType.CuteCharm, PIDType.ChainShiny, PIDType.None]
            : unown
            ? [PIDType.Method_1_Unown, PIDType.Method_2_Unown, PIDType.Method_4_Unown]
            : [PIDType.Method_1, PIDType.Method_2, PIDType.Method_4, PIDType.BACD_U, PIDType.None];

        var allowed = order.Where(t => rc.IsCompatible(t, pk) == RandomCorrelationRating.Match).ToArray();
        if (allowed.Length == 0)
            allowed = order.Where(t => rc.IsCompatible(t, pk) == RandomCorrelationRating.NotIdeal).ToArray();
        if (allowed.Length == 0)
            return new(FixStatus.Unsupported, Loc.Get("unsupported_enc", SpeciesName.GetSpeciesName(pk.Species, Loc.SpeciesLanguage), rc.GetSuggestedCorrelation()));

        // BACD (cadeaux événement) : moitiés du PID inversées + IVs de la méthode 1, comme Unown.
        var candidates = new List<Candidate>();
        var normal = allowed.Where(z => z is not (PIDType.BACD_U or PIDType.Pokewalker or PIDType.CuteCharm or PIDType.ChainShiny or PIDType.None)).ToArray();
        if (allowed.Contains(PIDType.Pokewalker) && pk.PersonalInfo is { } pi)
        {
            uint nat = (uint)pk.Nature;
            uint pw = PokewalkerRNG.GetPID(pk.TID16, pk.SID16, nat, pk.Gender, pi.Gender);
            if (pw % 25 == nat)
                candidates.Add(new Candidate(pw, GetIV32(pk) & 0x3FFFFFFFu, 0, PIDType.Pokewalker));
        }
        if (allowed.Contains(PIDType.CuteCharm) && pk.PersonalInfo is { } pic && pk.Gender is 0 or 1)
        {
            uint nat = (uint)pk.Nature;
            uint cc = pk.Gender == 0 ? CuteCharm4.GetPIDMale(pic.Gender, nat) : CuteCharm4.GetPIDFemale(nat);
            candidates.Add(new Candidate(cc, GetIV32(pk) & 0x3FFFFFFFu, 0, PIDType.CuteCharm));
        }
        if (allowed.Contains(PIDType.ChainShiny) && pk.IsShiny)
        {
            foreach (var (pid, iv, dist) in ChainShinySearch.Search(pk, GetAbilityParity(pk)).Take(60))
                candidates.Add(new Candidate(pid, iv, dist, PIDType.ChainShiny));
        }
        if (allowed.Contains(PIDType.None))
            candidates.AddRange(GetUncorrelated(pk));
        if (normal.Length != 0)
            candidates.AddRange(Search(pk, normal, unown));
        if (allowed.Contains(PIDType.BACD_U))
            candidates.AddRange(Search(pk, [PIDType.Method_1_Unown], true, PIDType.BACD_U));
        // Ne jamais changer le chromatisme.
        uint idXor = (uint)(pk.TID16 ^ pk.SID16);
        candidates.RemoveAll(z => (((z.Pid >> 16) ^ (z.Pid & 0xFFFF) ^ idXor) < 8) != pk.IsShiny);
        if (candidates.Count == 0)
            return new(FixStatus.NoSolution, Loc.Get("no_pid"));

        PKM? fallback = null;
        Candidate fallbackCand = default;
        var ordered = candidates.OrderBy(z => z.Distance).ThenBy(z => Array.IndexOf(order, z.Type)).ToList();
        if (Settings.KeepPid)
        {
            // Candidates that keep the current PID come first.
            var keep = GetKeepPidCandidates(pk, allowed, unown, g3);
            keep.RemoveAll(z => !ordered.Any(o => o.Pid == z.Pid) && (((z.Pid >> 16) ^ (z.Pid & 0xFFFF) ^ idXor) < 8) != pk.IsShiny);
            ordered.InsertRange(0, keep.OrderBy(z => z.Distance));
        }
        foreach (var c in ordered.Take(MaxVerified))
        {
            var test = pk.Clone();
            Apply(test, c);
            var result = new LegalityAnalysis(test);
            if (result.HasResult(LegalityCheckResultCode.PIDTypeMismatch))
                continue;

            if (result.Valid)
            {
                Apply(pk, c);
                return new(FixStatus.Fixed, "", pk, c.Type.ToString(), true);
            }
            if (fallback is null)
            {
                fallback = test;
                fallbackCand = c;
            }
        }

        if (fallback is not null)
        {
            Apply(pk, fallbackCand);
            return new(FixStatus.Fixed, Loc.Get("other_warnings"), pk, fallbackCand.Type.ToString(), false);
        }
        return new(FixStatus.NoSolution, Loc.Get("no_candidate"));
    }

    /// <summary>PID kept as is: the IVs are whatever the RNG frames after that PID produce (methods 1, 2 and 4).</summary>
    private static List<Candidate> GetKeepPidCandidates(PKM pk, PIDType[] allowed, bool unown, bool g3)
    {
        var list = new List<Candidate>();
        uint pid = pk.PID;
        uint target = GetIV32(pk) & 0x3FFFFFFFu;
        bool swapped = unown || allowed.Contains(PIDType.BACD_U);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int count = swapped
            ? LCRNGReversal.GetSeeds(seeds, pid & 0xFFFF0000, pid << 16)
            : LCRNGReversal.GetSeeds(seeds, pid << 16, pid & 0xFFFF0000);
        bool m1 = allowed.Any(z => z is PIDType.Method_1 or PIDType.Method_1_Unown or PIDType.BACD_U);
        bool m2 = allowed.Any(z => z is PIDType.Method_2 or PIDType.Method_2_Unown);
        bool m4 = allowed.Any(z => z is PIDType.Method_4 or PIDType.Method_4_Unown);
        for (int i = 0; i < count; i++)
        {
            uint st = LCRNG.Next2(seeds[i]);
            uint c = LCRNG.Next15(ref st), d = LCRNG.Next15(ref st), e = LCRNG.Next15(ref st);
            var t1 = allowed.Contains(PIDType.BACD_U) ? PIDType.BACD_U : unown ? PIDType.Method_1_Unown : PIDType.Method_1;
            if (m1)
                list.Add(Make(pid, c, d, target, t1));
            if (m2)
                list.Add(Make(pid, d, e, target, unown ? PIDType.Method_2_Unown : PIDType.Method_2));
            if (m4)
                list.Add(Make(pid, c, e, target, unown ? PIDType.Method_4_Unown : PIDType.Method_4));
        }
        return list;

        static Candidate Make(uint pid, uint iv1, uint iv2, uint target, PIDType type)
        {
            uint iv30 = iv1 | (iv2 << 15);
            return new Candidate(pid, iv30, Distance(iv30, target), type);
        }
    }

    /// <summary>Œufs : PID actuel conservé, IVs décalés d'un ou deux points jusqu'à ce qu'aucune méthode ne corresponde.</summary>
    private static List<Candidate> GetUncorrelated(PKM pk)
    {
        var list = new List<Candidate>();
        uint current = GetIV32(pk) & 0x3FFFFFFFu;
        for (int stat = -1; stat < 6; stat++)
        {
            foreach (int delta in stat < 0 ? [0] : new[] { 1, -1, 2, -2 })
            {
                uint iv = current;
                if (stat >= 0)
                {
                    int value = (int)((current >> (5 * stat)) & 0x1F) + delta;
                    if (value is < 0 or > 31)
                        continue;
                    iv = (current & ~(0x1Fu << (5 * stat))) | ((uint)value << (5 * stat));
                }
                var test = pk.Clone();
                SetIV32(test, (GetIV32(test) & 0xC0000000u) | iv);
                if (MethodFinder.Analyze(test).Type != PIDType.None)
                    continue;
                list.Add(new Candidate(pk.PID, iv, Distance(iv, current), PIDType.None));
            }
        }
        return list;
    }

    private static uint GetIV32(PKM pk) => pk is PK3 p3 ? p3.IV32 : ((G4PKM)pk).IV32;

    private static void SetIV32(PKM pk, uint value)
    {
        if (pk is PK3 p3)
            p3.IV32 = value;
        else
            ((G4PKM)pk).IV32 = value;
    }

    private static void Apply(PKM pk, in Candidate c)
    {
        pk.PID = c.Pid;
        // IVs seuls : conserver les bits œuf (30) et talent (31) de IV32.
        SetIV32(pk, (GetIV32(pk) & 0xC0000000u) | c.Iv30);
        if (pk.PartyStatsPresent)
            pk.ResetPartyStats();
        pk.RefreshChecksum();
    }

    private static List<Candidate> Search(PKM pk, PIDType[] allowed, bool swap, PIDType? forced = null)
    {
        bool isUnown = pk is PK3 && pk.Species == (ushort)Species.Unown; // forme d'Unown liée au PID en gén. 3 uniquement
        uint tsv = (uint)(pk.TID16 ^ pk.SID16);
        bool shiny = pk.IsShiny;
        uint nature = (uint)pk.Nature;
        uint abilityBit = GetAbilityParity(pk);
        byte ratio = pk.PersonalInfo.Gender;
        byte gender = pk.Gender;
        byte form = pk.Form;
        bool checkWurmple = pk.Species == (ushort)Species.Wurmple || WurmpleUtil.IsWurmpleEvo(pk.Species);
        var wurmple = WurmpleUtil.GetWurmpleEvoVal(pk.PID);
        uint target = GetIV32(pk) & 0x3FFFFFFFu;

        bool m1 = allowed.Any(z => z is PIDType.Method_1 or PIDType.Method_1_Unown);
        bool m2 = allowed.Any(z => z is PIDType.Method_2 or PIDType.Method_2_Unown);
        bool m4 = allowed.Any(z => z is PIDType.Method_4 or PIDType.Method_4_Unown);
        var t1 = forced ?? (swap ? PIDType.Method_1_Unown : PIDType.Method_1);
        var t2 = swap ? PIDType.Method_2_Unown : PIDType.Method_2;
        var t4 = swap ? PIDType.Method_4_Unown : PIDType.Method_4;

        var results = new Candidate[ChunkCount * 3];
        Parallel.For(0, ChunkCount, chunk =>
        {
            Candidate b1 = default, b2 = default, b4 = default;
            int d1 = int.MaxValue, d2 = int.MaxValue, d4 = int.MaxValue;
            uint start = (uint)chunk << ChunkBits;
            for (uint i = 0; i < (1u << ChunkBits); i++)
            {
                uint seed = start + i;
                uint s1 = LCRNG.Next(seed);
                uint s2 = LCRNG.Next(s1);
                uint a = s1 >> 16, b = s2 >> 16;
                uint pid = swap ? (a << 16) | b : (b << 16) | a;

                if ((pid & 1) != abilityBit || pid % 25 != nature)
                    continue;
                if ((((pid >> 16) ^ (pid & 0xFFFF) ^ tsv) < 8) != shiny)
                    continue;
                if (EntityGender.GetFromPIDAndRatio(pid, ratio) != gender)
                    continue;
                if (isUnown && EntityPID.GetUnownForm3(pid) != form)
                    continue;
                if (checkWurmple && WurmpleUtil.GetWurmpleEvoVal(pid) != wurmple)
                    continue;

                uint s3 = LCRNG.Next(s2);
                uint s4 = LCRNG.Next(s3);
                uint c = (s3 >> 16) & 0x7FFF, d = (s4 >> 16) & 0x7FFF;
                if (m1)
                    Consider(pid, c, d, target, t1, ref d1, ref b1);
                if (m2 || m4)
                {
                    uint e = (LCRNG.Next(s4) >> 16) & 0x7FFF;
                    if (m2)
                        Consider(pid, d, e, target, t2, ref d2, ref b2);
                    if (m4)
                        Consider(pid, c, e, target, t4, ref d4, ref b4);
                }
            }
            results[chunk * 3] = d1 == int.MaxValue ? default : b1;
            results[chunk * 3 + 1] = d2 == int.MaxValue ? default : b2;
            results[chunk * 3 + 2] = d4 == int.MaxValue ? default : b4;
        });

        return results.Where(z => z.Pid != 0 || z.Iv30 != 0 || z.Distance != 0).ToList();
    }

    /// <summary>Parité du PID imposée par le talent : bit stocké en gén. 3, talent parmi les deux possibles en gén. 4.</summary>
    private static uint GetAbilityParity(PKM pk)
    {
        if (pk is PK3 p3)
            return p3.AbilityBit ? 1u : 0u;
        var pi = pk.PersonalInfo;
        bool a0 = pi.GetAbilityAtIndex(0) == pk.Ability, a1 = pi.GetAbilityAtIndex(1) == pk.Ability;
        if (a0 != a1)
            return a1 ? 1u : 0u;
        return pk.PID & 1;
    }

    private static void Consider(uint pid, uint iv1, uint iv2, uint target, PIDType type, ref int best, ref Candidate cand)
    {
        uint iv30 = iv1 | (iv2 << 15);
        int dist = Distance(iv30, target);
        if (dist >= best)
            return;
        best = dist;
        cand = new Candidate(pid, iv30, dist, type);
    }

    private static int Distance(uint a, uint b)
    {
        int sum = 0;
        for (int shift = 0; shift < 30; shift += 5)
            sum += Math.Abs((int)((a >> shift) & 0x1F) - (int)((b >> shift) & 0x1F));
        return sum;
    }
}
