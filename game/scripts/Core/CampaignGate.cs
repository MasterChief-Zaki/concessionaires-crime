using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Investigation;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// The check that stands before a Campaign's prologue, before its case and before Continue: the game's own files first,
/// then whether the model answers. What it says is the same everywhere (no key, no credit, a rate limit...), in the
/// player's language, except that a model that does not answer names the button to press again.
/// </summary>
public static class CampaignGate
{
    private static bool _warned;

    /// <summary>TEST TOOL (debug builds): the check fails at once, as if the model did not answer.</summary>
    public static bool DebugUnreachable { get; set; }

    /// <summary>Back at the menu: the next new case warns again when too few free requests are left for it.</summary>
    public static void ForgetWarning() => _warned = false;

    /// <summary>
    /// Runs the check. <paramref name="newCase"/> also reads the files a case is written from, and warns once when
    /// fewer free requests are left today than it needs: a warning, not a refusal, so the next check goes ahead.
    /// Throws <see cref="OperationCanceledException"/> only when <paramref name="ct"/> fires.
    /// </summary>
    public static async Task<Verdict> CheckAsync(string unreachableKey, bool newCase, CancellationToken ct)
    {
        var unreachable = DebugUnreachable && OS.IsDebugBuild();
        if (CaseGenerationService.Instance.IsDebugCase && !unreachable)
        {
            // A --case= debug run already holds a Ready case: no model, no network.
            return Verdict.Go;
        }

        if (newCase)
        {
            try
            {
                // Unread until now, a bad file would only show once the prologue was played and the case written.
                InvestigationScene.LoadContent();
            }
            catch (Exception exception)
            {
                GD.PushError($"[cases] the Campaign's files are not usable: {exception.Message}");
                return new Verdict(false, "ui.topic.start_failed");
            }
        }

        var result = unreachable
            ? new ModelCheck(false, null, false, false, null, "test: the model is unreachable", OpenRouter: false)
            : await ModelHealth.CheckAsync(newCase, ct);
        GD.Print($"[cases] model check: {(result.Ok ? "ok" : "failed")}, {result.Detail}" +
            (result.FreeRequestsLeft is { } left ? $", {left} free requests left today" : string.Empty));
        ct.ThrowIfCancellationRequested();
        var locale = SettingsService.Instance.CurrentLocale;
        if (!result.Ok)
        {
            // A failure the player can name and fix (no key, no credit...) says so; otherwise the general line.
            var key = ModelFailureText.KeyFor(result.Kind, result.NoKey, result.FreeModels, result.RetryAfter, result.OpenRouter);
            return new Verdict(
                false,
                key == ModelFailureText.Unreachable ? unreachableKey : ModelFailureText.Format(Text(key), result.RetryAfter, locale),
                result.NoKey);
        }

        if (newCase && !_warned && result.FreeRequestsLeft is { } free && free < OpenRouterAccount.RequestsPerCase)
        {
            _warned = true;
            var warning = Text("ui.topic.free_requests_left")
                .Replace("{0}", NumberFormat.Integer(free, locale), StringComparison.Ordinal)
                .Replace("{1}", NumberFormat.Integer(OpenRouterAccount.RequestsPerCase, locale), StringComparison.Ordinal);
            return new Verdict(false, warning, OnlyWarns: true);
        }

        return Verdict.Go;
    }

    private static string Text(string key) => TranslationServer.Translate(key);

    /// <summary>
    /// What the check found: go on, or a line for the player (a translation key, or text already in their language).
    /// <c>NoKey</c> is true when the fix is an OpenRouter key in the options, <c>OnlyWarns</c> when the player may go on
    /// all the same.
    /// </summary>
    public sealed record Verdict(bool Passed, string Message, bool NoKey = false, bool OnlyWarns = false)
    {
        public static Verdict Go { get; } = new(true, string.Empty);
    }
}
