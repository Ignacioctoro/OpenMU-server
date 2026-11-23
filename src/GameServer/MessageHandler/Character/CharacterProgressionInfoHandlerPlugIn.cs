namespace MUnique.OpenMU.GameServer.MessageHandler.Character;

using System.Runtime.InteropServices;
using System.Text.Json;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.PlugIns;

/// <summary>Reports configured stat limits and experience thresholds to the character's client.</summary>
[PlugIn]
[Display(Name = "Character Progression Information", Description = "Reports stat caps, maximum levels and experience thresholds.")]
[Guid("56192E15-8C58-4E5F-86D0-334537AC8159")]
[BelongsToGroup(CharacterGroupHandlerPlugIn.GroupKey)]
internal sealed class CharacterProgressionInfoHandlerPlugIn : ISubPacketHandlerPlugIn
{
    public bool IsEncryptionExpected => false;

    public byte Key => 0xE1;

    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != 4 || player.SelectedCharacter is not { CharacterClass: { } characterClass } character
            || player is not RemotePlayer { Connection: { Connected: true } connection })
        {
            return;
        }

        BuffHudProtocol.EnableDetails((RemotePlayer)player);
        int level = (int)(player.Attributes?[Stats.Level] ?? 1);
        int masterLevel = (int)(player.Attributes?[Stats.MasterLevel] ?? 0);
        var attributes = new[] { Stats.BaseStrength, Stats.BaseAgility, Stats.BaseVitality, Stats.BaseEnergy, Stats.BaseLeadership };
        var limits = attributes.Select(attribute =>
        {
            var configured = characterClass.GetStatAttribute(attribute)?.Attribute?.MaximumValue;
            return configured.HasValue ? (int)Math.Clamp(configured.Value, 0, ushort.MaxValue) : ushort.MaxValue;
        }).ToArray();

        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            CharacterName = character.Name,
            Class = (int)characterClass.Number,
            IsMasterClass = characterClass.IsMasterClass,
            MaximumLevel = (int)player.GameContext.Configuration.MaximumLevel,
            MaximumMasterLevel = (int)player.GameContext.Configuration.MaximumMasterLevel,
            BaseStatLimits = limits,
            Level = level,
            MasterLevel = masterLevel,
            NormalStart = Threshold(player.GameContext.ExperienceTable, level),
            NormalNext = Threshold(player.GameContext.ExperienceTable, level + 1),
            MasterStart = Threshold(player.GameContext.MasterExperienceTable, masterLevel),
            MasterNext = Threshold(player.GameContext.MasterExperienceTable, masterLevel + 1),
        });
        await connection.SendAsync(WritePacket).ConfigureAwait(false);

        // Buffs may have been restored before the client's first progression query arrived.
        foreach (var effect in player.MagicEffectList.GetActiveEffectsSnapshot())
        {
            await DeActivateMagicEffectPlugIn.SendBuffHudDetailsAsync((RemotePlayer)player, effect).ConfigureAwait(false);
        }

        int WritePacket()
        {
            int length = 5 + payload.Length;
            var data = connection.Output.GetSpan(length)[..length];
            data[0] = 0xC2;
            data[1] = (byte)(length >> 8);
            data[2] = (byte)length;
            data[3] = 0xF3;
            data[4] = this.Key;
            payload.CopyTo(data[5..]);
            return length;
        }
    }

    private static ulong Threshold(long[] table, int index) =>
        (ulong)Math.Max(0, table[Math.Clamp(index, 0, table.Length - 1)]);
}
