using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Case;

/// <summary>
/// The game's own files that every Campaign case is played on: the template, what the suspects are told of the night,
/// the witnesses' menus and the suspects' profiles. The investigation cannot open without all of them, so they are read
/// whole before a case is started, while nothing is lost by stopping, and again when it opens.
/// </summary>
public sealed record CampaignContent(
    CaseTemplate Template,
    AgentSetting Setting,
    IReadOnlyDictionary<string, StaticNpcDef> Testimony,
    IReadOnlyDictionary<string, AgentProfile> Profiles)
{
    public const string TemplatePath = "res://content/investigation/case_template.json";

    /// <summary>What the suspects' model is told of the night and the house.</summary>
    public const string SettingPath = "res://content/investigation/setting.json";

    /// <summary>The suspects' profiles, one file each, named by id.</summary>
    public const string AgentsFolder = "res://content/investigation/agents/";

    /// <param name="read">Reads a file's text by its Godot path; throws an <see cref="IOException"/> when it cannot.</param>
    /// <exception cref="IOException">A file is missing or cannot be read.</exception>
    /// <exception cref="FormatException">A file is broken, still holds a placeholder or is somebody else's; the message names it.</exception>
    public static CampaignContent Load(Func<string, string> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var template = Read(TemplatePath, CaseJson.DeserializeTemplate);
        return new CampaignContent(
            template,
            Read(SettingPath, AgentSetting.FromJson),
            template.StaticNpcs.ToDictionary(
                n => n.NpcId, n => Own(n.TestimonyDialoguePath, n.NpcId, StaticDialogueLoader.Parse, d => d.Npc.Value), StringComparer.Ordinal),
            template.Agents.ToDictionary(
                id => id, id => Own($"{AgentsFolder}{id}.json", id, AgentProfile.FromJson, p => p.Id), StringComparer.Ordinal));

        T Read<T>(string path, Func<string, T> parse)
        {
            var text = read(path);
            try
            {
                return parse(text);
            }
            catch (Exception exception) when (exception is FormatException or DialogueFormatException or JsonException or ArgumentException)
            {
                throw new FormatException($"{path}: {exception.Message}", exception);
            }
        }

        T Own<T>(string path, string id, Func<string, T> parse, Func<T, string> owner)
        {
            var file = Read(path, parse);
            return owner(file) == id ? file : throw new FormatException($"{path}: it should be {id}'s, but it is {owner(file)}'s.");
        }
    }

    /// <summary>The case, compiled on this content.</summary>
    public CompiledCase Compile(GeneratedCase c, ILineText strings) => CaseCompiler.Compile(c, Template, Testimony, Profiles, strings);
}
