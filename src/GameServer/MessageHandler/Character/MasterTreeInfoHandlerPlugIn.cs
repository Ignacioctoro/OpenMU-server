namespace MUnique.OpenMU.GameServer.MessageHandler.Character;

using System.Runtime.InteropServices;
using System.Text.Json;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.PlugIns;

/// <summary>Provides the configured S6 master tree to the client without changing character data.</summary>
[PlugIn]
[Display(Name = "Master Tree Information", Description = "Reports master tree nodes, requirements and learned levels to the client.")]
[Guid("A989AE02-9115-4C02-9B3E-67A18947160B")]
[BelongsToGroup(CharacterGroupHandlerPlugIn.GroupKey)]
internal sealed class MasterTreeInfoHandlerPlugIn : ISubPacketHandlerPlugIn
{
    public bool IsEncryptionExpected => false;

    public byte Key => 0xE0;

    public ValueTask HandlePacketAsync(Player player, Memory<byte> packet) =>
        packet.Length == 4 ? SendAsync(player) : ValueTask.CompletedTask;

    internal static async ValueTask SendAsync(Player player)
    {
        if (player.SelectedCharacter is not { CharacterClass: { } characterClass } character
            || player is not RemotePlayer { Connection: { Connected: true } connection })
        {
            return;
        }

        var learned = character.LearnedSkills.ToList();
        var nodes = player.GameContext.Configuration.Skills
            .Where(skill => skill.MasterDefinition is not null && skill.QualifiedCharacters.Contains(characterClass))
            .Select(skill =>
            {
                var definition = skill.MasterDefinition!;
                var index = skill.GetMasterSkillIndex(characterClass);
                var entry = learned.FirstOrDefault(value => value.Skill == skill);
                var level = entry?.Level ?? 0;
                var cost = level == 0 ? definition.MinimumLevel : 1;
                var requirements = definition.RequiredMasterSkills.Select(required => new
                {
                    SkillId = (int)required.Number,
                    Name = required.Name.GetTranslation(player.Culture) ?? string.Empty,
                    Level = required.MasterDefinition is null ? 1 : 10,
                    Met = required.MasterDefinition is null
                        ? player.SkillList?.ContainsSkill((ushort)required.Number) == true
                        : learned.Any(value => value.Skill == required && value.Level >= 10),
                }).ToArray();
                var rankMet = definition.Rank <= 1 || learned.Any(value =>
                    value.Skill?.MasterDefinition is { } parent && parent.Root == definition.Root
                    && parent.Rank == definition.Rank - 1 && value.Level >= 10);
                var current = entry?.CalculateDisplayValue() ?? 0;
                var preview = new SkillEntry { Skill = skill, Level = Math.Min(definition.MaximumLevel, level + cost) };
                var next = preview.CalculateDisplayValue();
                return new
                {
                    Index = (int)index,
                    SkillId = (int)skill.Number,
                    Name = skill.Name.GetTranslation(player.Culture) ?? string.Empty,
                    Root = definition.Root?.Name.GetTranslation(player.Culture) ?? string.Empty,
                    Rank = (int)definition.Rank,
                    Maximum = (int)definition.MaximumLevel,
                    Cost = (int)cost,
                    Level = level,
                    Current = float.IsFinite(current) ? current : 0,
                    Next = float.IsFinite(next) ? next : 0,
                    RankMet = rankMet,
                    Requirements = requirements,
                    CanLearn = level < definition.MaximumLevel && character.MasterLevelUpPoints >= cost
                        && (level > 0 || (rankMet && requirements.All(required => required.Met))),
                };
            })
            .Where(node => node.Index > 0)
            .OrderBy(node => node.Index)
            .ToArray();

        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            CharacterName = character.Name,
            Class = (int)characterClass.Number,
            Points = (int)character.MasterLevelUpPoints,
            Nodes = nodes,
        });
        const int headerLength = 5;
        if (payload.Length > ushort.MaxValue - headerLength)
        {
            return;
        }

        await connection.SendAsync(WritePacket).ConfigureAwait(false);

        int WritePacket()
        {
            int length = headerLength + payload.Length;
            var data = connection.Output.GetSpan(length)[..length];
            data[0] = 0xC2;
            data[1] = (byte)(length >> 8);
            data[2] = (byte)length;
            data[3] = 0xF3;
            data[4] = 0xE0;
            payload.CopyTo(data[headerLength..]);
            return length;
        }
    }
}
