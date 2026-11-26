#nullable enable
using System.Collections.Concurrent;
using System.Text.Json;
using Discord;
using EssentialsQuasar.Services;
using EssentialsQuasar.Ui;
using Microsoft.Extensions.Logging;
using Quasar.Plugin.Abstractions.Discord;

namespace EssentialsQuasar.Discord;

/// <summary>
/// Confirmation buttons for the Discord command. Pending actions are keyed by a
/// short id, so a custom id stays inside Discord's 100 character limit whatever
/// the player and home names are.
/// </summary>
public sealed class EssentialsInteractionButtons : IQuasarDiscordInteractionHandler
{
    private sealed record Pending(
        string ServerId,
        ulong UserId,
        string Player,
        string Home,
        DateTime ExpiresUtc
    );

    private static readonly ConcurrentDictionary<string, Pending> PendingActions = new(
        StringComparer.Ordinal
    );

    private readonly EssentialsCompanion companion;
    private readonly ILogger<EssentialsInteractionButtons> log;

    public EssentialsInteractionButtons(
        EssentialsCompanion companion,
        ILogger<EssentialsInteractionButtons> log
    )
    {
        this.companion = companion;
        this.log = log;
    }

    public string CustomIdPrefix => EssentialsIdentity.DiscordCommandName;

    public static string Pend(string serverId, ulong userId, string player, string home)
    {
        Cleanup();
        if (PendingActions.Count >= 1000)
        {
            string? oldest = PendingActions
                .OrderBy(pair => pair.Value.ExpiresUtc)
                .Select(pair => pair.Key)
                .FirstOrDefault();
            if (oldest is not null)
                PendingActions.TryRemove(oldest, out _);
        }

        string id = Guid.NewGuid().ToString("N").Substring(0, 12);
        PendingActions[id] = new Pending(
            serverId,
            userId,
            player,
            home,
            DateTime.UtcNow.AddMinutes(5)
        );
        return id;
    }

    public async Task HandleAsync(IDiscordInteraction interaction, CancellationToken cancellationToken)
    {
        Cleanup();
        string customId = interaction switch
        {
            IComponentInteraction component => component.Data.CustomId,
            IModalInteraction modal => modal.Data.CustomId,
            _ => "",
        };

        if (!customId.StartsWith(CustomIdPrefix + ":", StringComparison.Ordinal))
        {
            await interaction.RespondAsync("This button is not an Essentials action.", ephemeral: true);
            return;
        }

        string[] parts = customId.Split(':');
        if (parts.Length < 3)
        {
            await interaction.RespondAsync("This Essentials action is incomplete.", ephemeral: true);
            return;
        }

        string action = parts[1];
        string id = parts[2];

        if (action == "cancel")
        {
            PendingActions.TryRemove(id, out _);
            if (interaction is IComponentInteraction cancel)
                await cancel.UpdateAsync(message =>
                {
                    message.Content = "Cancelled.";
                    message.Components = new ComponentBuilder().Build();
                });
            else
                await interaction.RespondAsync("Cancelled.", ephemeral: true);
            return;
        }

        if (action != "confirm" || !PendingActions.TryGetValue(id, out Pending? pending))
        {
            await interaction.RespondAsync(
                "This confirmation expired. Run the command again.",
                ephemeral: true
            );
            return;
        }

        if (pending.UserId != interaction.User.Id)
        {
            await interaction.RespondAsync(
                "This confirmation belongs to another user.",
                ephemeral: true
            );
            return;
        }

        if (!PendingActions.TryRemove(id, out pending))
        {
            await interaction.RespondAsync(
                "This confirmation expired. Run the command again.",
                ephemeral: true
            );
            return;
        }

        if (pending.ExpiresUtc < DateTime.UtcNow)
        {
            await interaction.RespondAsync(
                "This confirmation expired. Run the command again.",
                ephemeral: true
            );
            return;
        }

        try
        {
            JsonElement response = await companion.SendToAsync(
                pending.ServerId,
                "homes.delete",
                new { player = pending.Player, home = pending.Home },
                cancellationToken
            );

            bool ok = EssentialsCompanion.Succeeded(response);
            string text = ok
                ? $"Deleted home '{pending.Home}' of {pending.Player}."
                : EssentialsCompanion.ErrorOf(response);

            if (interaction is IComponentInteraction component)
                await component.UpdateAsync(message =>
                {
                    message.Content = text;
                    message.Components = new ComponentBuilder().Build();
                });
            else
                await interaction.RespondAsync(text, ephemeral: true);
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Essentials Discord home-delete confirmation failed");
            await interaction.RespondAsync("Delete failed: " + e.Message, ephemeral: true);
        }
    }

    private static void Cleanup()
    {
        DateTime now = DateTime.UtcNow;
        foreach (var pair in PendingActions)
        {
            if (pair.Value.ExpiresUtc < now)
                PendingActions.TryRemove(pair.Key, out _);
        }
    }
}
