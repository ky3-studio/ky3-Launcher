//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___          __   __ _    _____
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \  __  __ \ \ / // \  | ____|
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | | \ \/ /  \ V // _ \ |  _|
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |  >  <    | |/ ___ \| |___
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/  /_/\_\   |_/_/   \_\_____|
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using Launcher.Core.Diagnostics;
using Launcher.Service.Game;
using Launcher.Service.Yae.Achievement;
using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace Launcher.Core.LifeCycle.InterProcess.Yae;

internal sealed class YaeNamedPipeServer : IAsyncDisposable
{
    private const string PipeName = "YaeAchievementPipe";

    // Keep this minimal: the dll exits only after every advertised prop has been pushed back.
    private static readonly InterestedPropType[] InterestedProps =
    [
        InterestedPropType.PlayerSCoin,
        InterestedPropType.PlayerWaitSubSCoin,
    ];

    private readonly CancellationTokenSource disposeCts = new();
    private readonly AsyncLock disposeLock = new();

    private readonly TargetNativeConfiguration config;
    private readonly ITaskContext taskContext;
    private readonly IProcess gameProcess;

    private readonly NamedPipeServerStream serverStream;

    private volatile bool disposed;

    public YaeNamedPipeServer(IServiceProvider serviceProvider, IProcess gameProcess, TargetNativeConfiguration config)
    {
        Verify.Operation(LauncherRuntime.IsProcessElevated, "ky3 Launcher must be elevated to use Yae.");

        taskContext = serviceProvider.GetRequiredService<ITaskContext>();

        this.gameProcess = gameProcess;
        this.config = config;

        // Yae is always running elevated, so we don't need to use ACL method.
        serverStream = new(PipeName);
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        await disposeCts.CancelAsync().ConfigureAwait(false);
        using (await disposeLock.LockAsync().ConfigureAwait(false))
        {
            // Discard
        }

        disposeCts.Dispose();
        await serverStream.DisposeAsync().ConfigureAwait(false);
    }

    public async ValueTask<ImmutableArray<YaeData>> GetDataArrayAsync(CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(disposed, "YaeNamedPipeServer is disposed.");

        using (await disposeLock.LockAsync().ConfigureAwait(false))
        {
            while (await GameLifeCycle.IsGameRunningAsync(taskContext).ConfigureAwait(false))
            {
                try
                {
                    using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token, token))
                    {
                        await serverStream.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
                        return GetDataArray(serverStream);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        return default;
    }

    private unsafe YaeData? HandleCommand(BinaryReader reader, BinaryWriter writer, TargetNativeConfiguration config)
    {
        YaeCommandKind kind = reader.Read<YaeCommandKind>();

        switch (kind)
        {
            case YaeCommandKind.RequestCmdId:
                {
                    writer.Write(config.AchievementCmdId);
                    writer.Write(config.StoreCmdId);
                    return default;
                }

            case YaeCommandKind.RequestRva:
                {
                    writer.Write(config.DoCmd);
                    writer.Write(config.UpdateNormalProperty);
                    writer.Write(config.NewString);
                    writer.Write(config.FindGameObject);
                    writer.Write(config.EventSystemUpdate);
                    writer.Write(config.SimulatePointerClick);
                    writer.Write(config.ToInt32);
                    writer.Write(config.TcpStatePtr);
                    writer.Write(config.SharedInfoPtr);
                    writer.Write(config.Decompress);
                    return default;
                }

            case YaeCommandKind.RequestResumeThread:
                {
                    gameProcess.ResumeMainThread();
                    return default;
                }

            case YaeCommandKind.LoadTasksPacket:
                {
                    writer.Write(config.AchievementCmdId);
                    writer.Write(config.StoreCmdId);
                    writer.Write(uint.MaxValue);
                    writer.Flush();
                    return default;
                }

            case YaeCommandKind.LoadTasksPlayerProp:
                {
                    foreach (InterestedPropType prop in InterestedProps)
                    {
                        writer.Write((uint)prop);
                    }

                    writer.Write(uint.MaxValue);
                    writer.Flush();
                    return default;
                }

            case YaeCommandKind.PushPacketData:
                {
                    ushort cmdId = reader.ReadUInt16();
                    int contentLength = reader.ReadInt32();
                    IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.RentExactly(contentLength);
                    reader.ReadExactly(owner.Memory.Span);
                    writer.Write(true);
                    writer.Flush();

                    YaeCommandKind mapped = cmdId switch
                    {
                        _ when cmdId == config.AchievementCmdId => YaeCommandKind.ResponseAchievement,
                        _ when cmdId == config.StoreCmdId => YaeCommandKind.ResponsePlayerStore,
                        _ => YaeCommandKind.None,
                    };

                    if (mapped is YaeCommandKind.None)
                    {
                        owner.Dispose();
                        return default;
                    }

                    return new(mapped, owner, contentLength);
                }

            case YaeCommandKind.ResponsePlayerProp:
                {
                    int contentLength = sizeof(YaePropertyTypeValue);
                    IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.RentExactly(contentLength);
                    reader.ReadExactly(owner.Memory.Span);
                    writer.Write(true);
                    writer.Flush();
                    return new(kind, owner, contentLength);
                }

            case YaeCommandKind.SessionEnd:
                {
                    writer.Write(true);
                    writer.Flush();
                    return YaeData.SessionEnd;
                }

            default:
                return default;
        }
    }

    private ImmutableArray<YaeData> GetDataArray(NamedPipeServerStream serverStream)
    {
        Debug.Assert(Thread.CurrentThread.IsBackground);

        // This method is never cancellable.
        // Yae will prompt error message if the server is closed.
        using BinaryReader reader = new(serverStream, Encoding.UTF8);
        using BinaryWriter writer = new(serverStream, Encoding.UTF8);

        ImmutableArray<YaeData>.Builder builder = ImmutableArray.CreateBuilder<YaeData>();
        while (gameProcess.IsRunning && serverStream.IsConnected)
        {
            try
            {
                // If command is SessionEnd, pipe client will close connection after HandleCommand.
                // Actually, yae exit after read the final bool value.
                if (HandleCommand(reader, writer, config) is { } data)
                {
                    if (data.Kind is YaeCommandKind.SessionEnd)
                    {
                        gameProcess.Kill();
                    }
                    else
                    {
                        builder.Add(data);
                    }
                }
            }
            catch (EndOfStreamException)
            {
                // Client closed.
            }
            catch (IOException)
            {
                // Pipe is broken.
            }
        }

        return builder.ToImmutable();
    }
}
