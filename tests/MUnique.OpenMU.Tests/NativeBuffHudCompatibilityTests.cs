// <copyright file="NativeBuffHudCompatibilityTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Buffers.Binary;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;

/// <summary>Regression coverage for the native HUD beside the official extended effect protocol.</summary>
[TestFixture]
public class NativeBuffHudCompatibilityTests
{
    /// <summary>The native progression query enables HUD details without changing the official effect fields.</summary>
    [Test]
    public async ValueTask NativeOwnerReceivesBothProtocolsAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(new ClientVersion(106, 3, ClientLanguage.English));
        await using var playerLifetime = player;
        await using var effect = CreateEffect();
        BuffHudProtocol.EnableDetails(player);

        await new DeActivateMagicEffectExtendedPlugIn(player).ActivateMagicEffectAsync(effect, player).ConfigureAwait(false);

        var data = output.ToArray();
        int size = MagicEffectStatusExtendedRef.GetRequiredSize(1);
        Assert.That(data, Has.Length.EqualTo(size + 10));
        Assert.That(new MagicEffectStatusExtended(data.AsMemory(0, size)).EffectId, Is.EqualTo(4));
        Assert.That(data.AsSpan(size, 6).ToArray(), Is.EqualTo(new byte[] { 0xC1, 10, 0xF3, 0xE8, 4, 1 }));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(size + 6, 4)), Is.InRange(59u, 60u));
    }

    /// <summary>Official clients which have not requested the native progression protocol receive no native metadata.</summary>
    [Test]
    public async ValueTask UnregisteredConnectionKeepsOfficialPacketLayoutAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(new ClientVersion(106, 3, ClientLanguage.English));
        await using var playerLifetime = player;
        await using var effect = CreateEffect();

        await new DeActivateMagicEffectExtendedPlugIn(player).ActivateMagicEffectAsync(effect, player).ConfigureAwait(false);

        Assert.That(output.ToArray(), Has.Length.EqualTo(MagicEffectStatusExtendedRef.GetRequiredSize(1)));
    }

    /// <summary>A changed effect sends the actual remaining time, while an ended effect cannot restore a stale HUD icon.</summary>
    [Test]
    public async ValueTask ShortenedAndDisposedEffectsKeepNativeHudSynchronizedAsync()
    {
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(new ClientVersion(106, 3, ClientLanguage.English));
        await using var playerLifetime = player;
        await using var effect = CreateEffect();
        BuffHudProtocol.EnableDetails(player);
        var view = new DeActivateMagicEffectExtendedPlugIn(player);
        effect.DecreaseTimer(20);

        await view.UpdateMagicEffectAsync(effect, player).ConfigureAwait(false);

        var data = output.ToArray();
        int size = MagicEffectStatusExtendedRef.GetRequiredSize(1);
        Assert.That(data, Has.Length.EqualTo(size + 10));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(size + 6, 4)), Is.InRange(39u, 40u));

        await effect.DisposeAsync().ConfigureAwait(false);
        output.SetLength(0);
        output.Position = 0;
        await view.UpdateMagicEffectAsync(effect, player).ConfigureAwait(false);
        Assert.That(output.ToArray(), Is.Empty);
    }

    private static MagicEffect CreateEffect() => new(
        TimeSpan.FromSeconds(60),
        new Persistence.BasicModel.MagicEffectDefinition { Number = 4, SendDuration = true },
        new MagicEffect.ElementWithTarget(new ConstantElement(10f), Stats.GreaterDamageBonus));
}
