using System;

public enum ObjectHeadMapSelectionMode
{
    Fixed = 0,
    Random = 1
}

[Serializable]
public sealed class ObjectHeadRoomSettings
{
    public const string CurrentRulesetVersion = "alpha-2026-09-16-common-authority-v4";
    public ObjectHeadMatchMode mode;

    public string rulesetVersion = CurrentRulesetVersion;
    public int minPlayers = 2;
    public int maxPlayers = 2;
    public ObjectHeadMapSelectionMode mapSelectionMode = ObjectHeadMapSelectionMode.Fixed;
    public string fixedMapId = "object_head_demo_01";
    public string[] randomMapPool = { "object_head_demo_01" };

    public ObjectHeadRoomSettings Copy()
    {
        return new ObjectHeadRoomSettings
        {
            rulesetVersion = rulesetVersion,
            mode = mode,
            minPlayers = minPlayers,
            maxPlayers = maxPlayers,
            mapSelectionMode = mapSelectionMode,
            fixedMapId = fixedMapId,
            randomMapPool = randomMapPool != null ? (string[])randomMapPool.Clone() : Array.Empty<string>()
        };
    }
}

[Serializable]
public sealed class ObjectHeadLobbyPlayer
{
    public string userId;
    public string username;
    public bool ready;
    public int playerIndex;
    public bool isAi;
    public ObjectHeadAIDifficulty aiDifficulty = ObjectHeadAIDifficulty.Normal;
    public ObjectHeadCharacterKind[] characters = Array.Empty<ObjectHeadCharacterKind>();
}

[Serializable]
public sealed class ObjectHeadSelectionRequest
{
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public ObjectHeadCharacterKind[] characters;
}

[Serializable]
public sealed class ObjectHeadLobbyState
{
    public bool isPrivate;
    public bool dedicatedAuthority;
    public bool authorityReady;
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public int revision;
    public string matchId;
    public string roomCode;
    public string hostUserId;
    public ObjectHeadRoomSettings settings = new ObjectHeadRoomSettings();
    public ObjectHeadLobbyPlayer[] players = Array.Empty<ObjectHeadLobbyPlayer>();
}

[Serializable]
public sealed class ObjectHeadRoomCodeRequest
{
    public string match_id;
}

[Serializable]
public sealed class ObjectHeadRoomCodeResponse
{
    public string room_code;
    public string match_id;
}

[Serializable]
public sealed class ObjectHeadPlayerHello
{
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public string username;
}

[Serializable]
public sealed class ObjectHeadReadyRequest
{
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public bool ready;
}

[Serializable]
public sealed class ObjectHeadSettingsRequest
{
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public ObjectHeadRoomSettings settings;
}

[Serializable]
public sealed class ObjectHeadLobbyRejection
{
    public int protocolVersion = ObjectHeadNetworkProtocol.ProtocolVersion;
    public string reason;
}

public static class ObjectHeadNetworkProtocol
{
    public const int ProtocolVersion = 12;

    public const long PlayerHello = 1;
    public const long LobbyState = 2;
    public const long ReadyRequest = 3;
    public const long SettingsRequest = 4;
    public const long GameStart = 5;
    public const long SelectionRequest = 6;
    public const long ReturnToLobby = 7;
    public const long LobbyJoinRejected = 8;

    // Gameplay opcodes are reserved now so lobby work never collides with them.
    public const long GameplayCommand = 100;
    public const long GameplayEvent = 101;
    public const long TerrainOperation = 110;
    public const long TerrainSync = 111;
    public const long StateSnapshot = 120;
}
