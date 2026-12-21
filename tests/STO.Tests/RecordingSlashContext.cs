using System.Runtime.CompilerServices;
using DSharpPlus.Commands.Processors.SlashCommands;
using DSharpPlus.Entities;

namespace STO.Tests;

public sealed record RecordingSlashContext : SlashCommandContext
{
    private List<string>? _messages;
    private List<DiscordEmbed>? _embeds;

    public List<string> Messages => _messages ??= [];
    public List<DiscordEmbed> Embeds => _embeds ??= [];

    public static RecordingSlashContext Create() =>
        (RecordingSlashContext)RuntimeHelpers.GetUninitializedObject(typeof(RecordingSlashContext));

    public override ValueTask RespondAsync(string content)
    {
        Messages.Add(content);
        return ValueTask.CompletedTask;
    }

    public override ValueTask RespondAsync(DiscordEmbed embed)
    {
        Embeds.Add(embed);
        return ValueTask.CompletedTask;
    }

    public override ValueTask RespondAsync(string content, DiscordEmbed embed)
    {
        Messages.Add(content);
        Embeds.Add(embed);
        return ValueTask.CompletedTask;
    }

    public override ValueTask RespondAsync(IDiscordMessageBuilder builder)
    {
        Messages.Add(builder?.ToString() ?? string.Empty);
        return ValueTask.CompletedTask;
    }
}
