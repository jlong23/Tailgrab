using System;
using System.Collections.Generic;
using System.Text;

namespace Tailgrab.Events.VRChat
{
    public interface IVRChatEvent : ITailgrabEvent
    {
        public abstract VRChatEventType VRChatEventType { get; }
    }

    public enum VRChatEventType
    {
        AvatarSecurityChange,
        EmojiSpawned,
        LiftupError,
        PenNetworkChange,
        PlayerAvatarChange,
        PlayerAvatarUnpack,
        PlayerJoined,
        PlayerLeft,
        PlayerDeselected,
        PlayerGroupModeration,
        PlayerModeration,
        PlayerNetwork,
        PlayerSelected,
        PrintSpawned,
        PropSpawned,
        StickerSpawned,
        VTKGroupModeration,
        VTKInitiated,
        VTKRequested,
        WorldChanged,
        Quit,

    }
}
