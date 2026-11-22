// <copyright file="KanturuInfoRequestHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.MiniGames;

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameServer.Properties;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handler for 0xD1/0x00 — KanturuInfoRequest.
/// The client sends this packet periodically while the gateway dialog is open
/// (every ~5 seconds via the Refresh button or the auto-refresh timer).
/// The server responds with a fresh 0xD1/0x00 StateInfo packet so the dialog
/// shows current player count and remaining time.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.KanturuInfoRequestHandlerPlugIn_Name), Description = nameof(PlugInResources.KanturuInfoRequestHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("D5F2B8A1-4C73-4E09-8A31-7B6F9E2C4D08")]
[BelongsToGroup(KanturuGroupHandlerPlugIn.GroupKey)]
internal class KanturuInfoRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => KanturuInfoRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < KanturuInfoRequest.Length
            || !player.OpenedNpc.IsNpcOf<KanturuGatewayPlugIn>(player.GameContext))
        {
            return;
        }

        await KanturuGatewayPlugIn.SendKanturuStateInfoAsync(player).ConfigureAwait(false);
    }
}

/// <summary>Answers read-only Kanturu queries from the Events menu (0xD1/0x20).</summary>
[PlugIn]
[Display(Name = "Kanturu Events Menu Status", Description = "Reports Kanturu state without interacting with the gateway.")]
[Guid("0D335B50-1503-42EE-AFD3-73E83CAA1874")]
[BelongsToGroup(KanturuGroupHandlerPlugIn.GroupKey)]
internal class KanturuEventsMenuStatusHandlerPlugIn : ISubPacketHandlerPlugIn
{
    public bool IsEncryptionExpected => false;

    public byte Key => 0x20;

    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != 4 || player.SelectedCharacter is null
            || player is not RemotePlayer { Connection: { Connected: true } connection })
        {
            return;
        }

        var info = await KanturuGatewayPlugIn.GetKanturuStateInfoAsync(player).ConfigureAwait(false);
        await connection.SendAsync(WritePacket).ConfigureAwait(false);

        int WritePacket()
        {
            const int length = 12;
            var data = connection.Output.GetSpan(length)[..length];
            data.Clear();
            data[0] = 0xC1;
            data[1] = length;
            data[2] = KanturuGroupHandlerPlugIn.GroupKey;
            data[3] = this.Key;
            if (info is { } state)
            {
                data[4] = (byte)state.State;
                data[5] = state.DetailState;
                data[6] = state.CanEnter ? (byte)1 : (byte)0;
                data[7] = (byte)Math.Clamp(state.UserCount, 0, 255);
                BinaryPrimitives.WriteUInt32LittleEndian(data[8..], (uint)Math.Max(0, state.RemainTime.TotalSeconds));
            }

            return length;
        }
    }
}

/// <summary>Reports the presence of Illusion of Kundun in Kalima 7 to the Events menu.</summary>
[PlugIn]
[Display(Name = "Kundun Events Menu Status", Description = "Reports the state of Illusion of Kundun in Kalima 7.")]
[Guid("C8EFFBE8-B5A6-4ED1-8F59-56035224A7E6")]
[BelongsToGroup(KanturuGroupHandlerPlugIn.GroupKey)]
internal sealed class KundunEventsMenuStatusHandlerPlugIn : ISubPacketHandlerPlugIn
{
    private const ushort Kalima7Map = 36;
    private const short KundunNumber = 275;

    public bool IsEncryptionExpected => false;

    public byte Key => 0x21;

    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != 4 || player.SelectedCharacter is null
            || player is not RemotePlayer { Connection: { Connected: true } connection })
        {
            return;
        }

        var map = await player.GameContext.GetMapAsync(Kalima7Map, createIfNotExists: false).ConfigureAwait(false);
        byte status = 0; // Kalima 7 is not loaded.
        if (map is not null)
        {
            status = !map.Definition.MonsterSpawns.Any(spawn => spawn.MonsterDefinition?.Number == KundunNumber)
                ? (byte)3 // No spawn is configured.
                : map.HasLivingMonster(KundunNumber) ? (byte)1 : (byte)2;
        }

        await connection.SendAsync(WritePacket).ConfigureAwait(false);

        int WritePacket()
        {
            const int length = 5;
            var data = connection.Output.GetSpan(length)[..length];
            data[0] = 0xC1;
            data[1] = length;
            data[2] = KanturuGroupHandlerPlugIn.GroupKey;
            data[3] = this.Key;
            data[4] = status;
            return length;
        }
    }
}
