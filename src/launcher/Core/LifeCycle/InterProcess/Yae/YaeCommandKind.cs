//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___          __   __ _    _____
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \  __  __ \ \ / // \  | ____|
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | | \ \/ /  \ V // _ \ |  _|
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |  >  <    | |/ ___ \| |___
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/  /_/\_\   |_/_/   \_\_____|
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

namespace Launcher.Core.LifeCycle.InterProcess.Yae;

internal enum YaeCommandKind : byte
{
    None = 0,

    // Not a wire value since 5.6.1, both packet kinds arrive as PushPacketData.
    ResponseAchievement = 1,
    ResponsePlayerStore = 2,
    ResponsePlayerProp = 3,
    PushPacketData = 4,
    LoadTasksPacket = 0xFA,
    LoadTasksPlayerProp = 0xFB,
    RequestCmdId = 252,
    RequestRva = 253,
    RequestResumeThread = 254,
    SessionEnd = 255,
}
