using System.Globalization;

namespace PIDFixer;

/// <summary>Minimal EN/FR localization.</summary>
public static class Loc
{
    public static string Language { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";

    /// <summary>PKHeX species-name language index matching <see cref="Language"/>.</summary>
    public static int SpeciesLanguage => Language == "fr" ? 3 : 2;

    public static string Get(string key, params object[] args)
    {
        if (!Table.TryGetValue(key, out var pair))
            return key;
        var format = Language == "fr" ? pair.Fr : pair.En;
        return args.Length == 0 ? format : string.Format(format, args);
    }

    private static readonly Dictionary<string, (string En, string Fr)> Table = new()
    {
        // Fixer messages
        ["unsupported_format"] = ("Unsupported format (generation 3 and later only).", "Format non géré (génération 3 et suivantes uniquement)."),
        ["nothing"] = ("No PID correlation error.", "Aucune erreur de corrélation PID."),
        ["unsupported_method"] = ("{0}: PID/IV method not handled directly.", "{0} : méthode PID/IV non gérée directement."),
        ["regen_fail"] = ("{0}: could not regenerate a valid correlation for this encounter ({1}).", "{0} : impossible de régénérer une corrélation valide pour cette rencontre ({1})."),
        ["no_correlation"] = ("The encounter has no PID/IV correlation that can be handled.", "Rencontre sans corrélation PID/IV gérable."),
        ["unsupported_enc"] = ("{0}: unsupported encounter type ({1}: fixed PID, Colosseum/XD, Channel…).", "{0} : type de rencontre non géré ({1} : PID fixe, Colosseum/XD, Channel…)."),
        ["no_pid"] = ("No PID matches the current nature/gender/ability/shininess.", "Aucun PID compatible avec nature/genre/talent/chromatisme actuels."),
        ["no_candidate"] = ("No candidate passes PKHeX legality validation.", "Aucun candidat ne passe la validation PKHeX."),
        ["other_warnings"] = ("correlation fixed, but other PKHeX warnings remain", "corrélation corrigée mais d'autres alertes PKHeX subsistent"),
        ["regenerated"] = ("regenerated", "régénéré"),

        // Status
        ["st_fixed"] = ("Fixed", "Corrigé"),
        ["st_nothing"] = ("OK", "OK"),
        ["st_unsupported"] = ("Unsupported", "Non géré"),
        ["st_nosolution"] = ("No solution", "Aucune solution"),

        // Menu
        ["menu_current"] = ("Fix the displayed Pokémon (gen 3-9)", "Corriger le Pokémon affiché (gén. 3 à 9)"),
        ["menu_save"] = ("Fix the whole save (party + boxes)", "Corriger toute la sauvegarde (équipe + boîtes)"),
        ["menu_options"] = ("Options", "Options"),
        ["opt_keep_pid"] = ("Keep the current PID when possible (IVs may change a lot)", "Garder le PID actuel si possible (les IVs peuvent beaucoup changer)"),
        ["menu_language"] = ("Language", "Langue"),

        // Dialogs
        ["gen12"] = ("This Pokémon is from generation 1 or 2 (no PID).", "Ce Pokémon est de génération 1 ou 2 (pas de PID)."),
        ["save_gen12"] = ("The loaded save is from generation 1 or 2 (no PID).", "La sauvegarde chargée est de génération 1 ou 2 (pas de PID)."),
        ["busy_title"] = ("Searching…", "Recherche…"),
        ["busy_text"] = ("Searching for a valid PID/IV combination. This can take a few seconds.", "Recherche d'un couple PID/IVs valide. Cela peut prendre quelques secondes."),
        ["busy_save"] = ("Analyzing {0} / {1}…", "Analyse {0} / {1}…"),
        ["preview_title"] = ("Review changes", "Aperçu des modifications"),
        ["preview_hint"] = ("Check the Pokémon to modify, then click Apply. Nothing is written before that.", "Cochez les Pokémon à modifier puis cliquez sur Appliquer. Rien n'est écrit avant."),
        ["col_where"] = ("Location", "Emplacement"),
        ["col_species"] = ("Pokémon", "Pokémon"),
        ["col_status"] = ("Status", "État"),
        ["col_pid"] = ("PID / EC (before → after)", "PID / EC (avant → après)"),
        ["col_ivs"] = ("IVs HP/Atk/Def/SpA/SpD/Spe (before → after)", "IVs PV/Att/Déf/AtS/DéS/Vit (avant → après)"),
        ["col_note"] = ("Method / note", "Méthode / remarque"),
        ["btn_apply"] = ("Apply", "Appliquer"),
        ["btn_cancel"] = ("Cancel", "Annuler"),
        ["btn_copy"] = ("Copy report", "Copier le rapport"),
        ["btn_csv"] = ("Save CSV…", "Enregistrer en CSV…"),
        ["csv_saved"] = ("Report saved.", "Rapport enregistré."),
        ["summary"] = ("Fixed: {0}   Unsupported / no solution: {1}   Nothing to fix: {2}", "Corrigés : {0}   Non corrigeables : {1}   Rien à corriger : {2}"),
        ["nothing_to_do"] = ("No PID correlation error found.", "Aucune erreur de corrélation PID trouvée."),
        ["applied"] = ("{0} Pokémon updated.", "{0} Pokémon modifié(s)."),
        ["party"] = ("Party {0}", "Équipe {0}"),
        ["box"] = ("Box {0} slot {1}", "Boîte {0} slot {1}"),
        ["editor"] = ("Editor", "Éditeur"),
    };
}
