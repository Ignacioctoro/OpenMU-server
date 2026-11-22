// <copyright file="CrywolfInfoRequestHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.MiniGames;

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Crywolf;
using MUnique.OpenMU.GameServer.Properties;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handler for 0xBD/0x00 — CrywolfInfoRequest, which the client sends when it entered the crywolf map.
/// The server responds with the state of the crywolf event.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.CrywolfInfoRequestHandlerPlugIn_Name), Description = nameof(PlugInResources.CrywolfInfoRequestHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("A8C3F517-2B6D-4E90-9F4A-1D7E3C5B8A26")]
[BelongsToGroup(CrywolfGroupHandlerPlugIn.GroupKey)]
internal class CrywolfInfoRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => CrywolfInfoRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < CrywolfInfoRequest.Length
            || CrywolfPlugIn.GetContext(player.GameContext) is not { } context)
        {
            return;
        }

        await context.ShowCurrentStateAsync(player).ConfigureAwait(false);
    }
}

/// <summary>Reports the weekly schedule and current Crywolf state to the Events menu.</summary>
[PlugIn]
[Display(Name = "Crywolf Events Menu Status", Description = "Reports Crywolf schedule and state without entering the map.")]
[Guid("2AB802DD-F289-4F1B-9CB3-0761275A0AE4")]
[BelongsToGroup(CrywolfGroupHandlerPlugIn.GroupKey)]
internal sealed class CrywolfEventsMenuStatusHandlerPlugIn : ISubPacketHandlerPlugIn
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

        var context = CrywolfPlugIn.GetContext(player.GameContext);
        var definition = context?.Definition;
        var days = definition?.StartDays?.ToArray() ?? Array.Empty<DayOfWeek>();
        var times = definition?.StartTimes?.Distinct().Order().ToArray() ?? Array.Empty<TimeOnly>();
        var dayMask = days.Aggregate(0, (mask, day) => mask | (1 << (int)day));
        var nextStart = GetSecondsUntilStart(days, times, player.GameContext.ServerTimeZone, DateTime.UtcNow);
        var state = context?.State ?? CrywolfState.None;
        var hasAltarInfo = context is { IsEventServer: true } && (state is CrywolfState.Ready or CrywolfState.Start);
        int shield = 0, contracted = 0, altarCount = 0;
        if (hasAltarInfo && context is not null)
        {
            var info = context.GetStatueAndAltarInfo();
            shield = info.ShieldPercentage;
            altarCount = info.AltarStates.Count;
            contracted = info.AltarStates.Count(altar => (altar >> 4) == (byte)CrywolfAltarState.Contracted);
        }

        await connection.SendAsync(WritePacket).ConfigureAwait(false);

        int WritePacket()
        {
            // Header, availability, host, phase, occupation, shield/altars, timers, weekday mask, time slots.
            const int baseLength = 22;
            var count = Math.Min(times.Length, (byte.MaxValue - baseLength) / 2);
            var length = baseLength + count * 2;
            var data = connection.Output.GetSpan(length)[..length];
            data[0] = 0xC1;
            data[1] = (byte)length;
            data[2] = CrywolfGroupHandlerPlugIn.GroupKey;
            data[3] = this.Key;
            data[4] = context is null ? (byte)0 : context.IsEventServer ? (byte)1 : (byte)2;
            data[5] = definition?.GameServerId ?? 0;
            data[6] = (byte)state;
            data[7] = (byte)(context?.Occupation ?? CrywolfOccupationState.Peace);
            data[8] = hasAltarInfo ? (byte)Math.Clamp(shield, 0, 100) : byte.MaxValue;
            data[9] = (byte)Math.Clamp(contracted, 0, byte.MaxValue);
            data[10] = (byte)Math.Clamp(altarCount, 0, byte.MaxValue);
            data[11] = (byte)dayMask;
            data[12] = (byte)count;
            data[13] = times.Length > count ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteUInt32LittleEndian(data[14..], (uint)(context?.RemainingTime.TotalSeconds ?? 0));
            BinaryPrimitives.WriteUInt32LittleEndian(data[18..], nextStart);
            for (int i = 0; i < count; i++)
                BinaryPrimitives.WriteUInt16LittleEndian(data[(baseLength + i * 2)..], (ushort)(times[i].Hour * 60 + times[i].Minute));

            return length;
        }
    }

    private static uint GetSecondsUntilStart(DayOfWeek[] days, TimeOnly[] times, TimeZoneInfo zone, DateTime utcNow)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone).Date;
        for (int offset = 0; offset <= 7; offset++)
        {
            var date = today.AddDays(offset);
            if (!days.Contains(date.DayOfWeek)) continue;
            foreach (var time in times)
            {
                var local = DateTime.SpecifyKind(date.Add(time.ToTimeSpan()), DateTimeKind.Unspecified);
                if (zone.IsInvalidTime(local)) continue;
                var candidate = TimeZoneInfo.ConvertTimeToUtc(local, zone);
                if (candidate > utcNow)
                    return (uint)Math.Ceiling((candidate - utcNow).TotalSeconds);
            }
        }

        return uint.MaxValue;
    }
}
