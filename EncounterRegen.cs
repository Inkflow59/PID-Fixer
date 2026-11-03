using PKHeX.Core;

namespace PIDFixer;

/// <summary>
/// Repli générique : demande à la rencontre détectée par PKHeX de générer elle-même une corrélation valide
/// (PID/EC, IVs, tailles, type Téra…), en respectant nature, genre, talent, chromatisme et IVs d'origine
/// autant que possible, puis recopie ces valeurs sur le Pokémon.
/// </summary>
internal static class EncounterRegen
{
    private const int Attempts = 40;

    public static bool TryRegen(PKM pk, IEncounterable enc, out bool valid)
    {
        valid = false;
        if (enc is not IEncounterConvertible conv)
            return false;

        var tr = new SimpleTrainerInfo(pk.Version)
        {
            OT = pk.OriginalTrainerName,
            TID16 = pk.TID16,
            SID16 = pk.SID16,
            Gender = pk.OriginalTrainerGender,
            Language = pk.Language,
        };
        PKM? fallback = null;
        foreach (var criteria in GetCriteria(pk))
        {
            for (int i = 0; i < Attempts; i++)
            {
                PKM generated;
                try { generated = conv.ConvertToPKM(tr, criteria); }
                catch { break; }
                if (generated.GetType() != pk.GetType())
                    break;

                var test = pk.Clone();
                CopyFrom(generated, test);
                var la = new LegalityAnalysis(test);
                if (la.HasResult(LegalityCheckResultCode.PIDTypeMismatch))
                    continue;
                if (la.Valid)
                {
                    CopyFrom(generated, pk);
                    valid = true;
                    return true;
                }
                fallback ??= generated;
            }
        }

        if (fallback is null)
            return false;
        CopyFrom(fallback, pk);
        return true;
    }

    private static IEnumerable<EncounterCriteria> GetCriteria(PKM pk)
    {
        var ability = pk.AbilityNumber switch
        {
            1 => AbilityPermission.OnlyFirst,
            2 => AbilityPermission.OnlySecond,
            4 => AbilityPermission.OnlyHidden,
            _ => AbilityPermission.Any12H,
        };
        var baseCriteria = new EncounterCriteria
        {
            Gender = pk.Gender switch { 0 => Gender.Male, 1 => Gender.Female, _ => Gender.Genderless },
            Ability = ability,
            Nature = pk.Nature,
            Shiny = pk.IsShiny ? Shiny.Always : Shiny.Never,
        };
        yield return baseCriteria with
        {
            IV_HP = (sbyte)pk.IV_HP, IV_ATK = (sbyte)pk.IV_ATK, IV_DEF = (sbyte)pk.IV_DEF,
            IV_SPA = (sbyte)pk.IV_SPA, IV_SPD = (sbyte)pk.IV_SPD, IV_SPE = (sbyte)pk.IV_SPE,
        };
        yield return baseCriteria;
    }

    private static void CopyFrom(PKM src, PKM dest)
    {
        dest.PID = src.PID;
        dest.EncryptionConstant = src.EncryptionConstant;
        dest.SetIVs(src.GetIVs());
        if (dest.Nature != src.Nature)
            dest.Nature = src.Nature;
        if (dest.Gender != src.Gender)
            dest.Gender = src.Gender;
        if (dest.Ability != src.Ability)
            dest.Ability = src.Ability;
        if (dest.AbilityNumber != src.AbilityNumber)
            dest.AbilityNumber = src.AbilityNumber;
        if (src is IScaledSize s && dest is IScaledSize d)
        {
            d.HeightScalar = s.HeightScalar;
            d.WeightScalar = s.WeightScalar;
        }
        if (src is IScaledSize3 s3 && dest is IScaledSize3 d3)
            d3.Scale = s3.Scale;
        if (src is ITeraType st && dest is ITeraType dt)
            dt.TeraTypeOriginal = st.TeraTypeOriginal;
        if (dest.PartyStatsPresent)
            dest.ResetPartyStats();
        dest.RefreshChecksum();
    }
}
