#pragma semicolon 1
#pragma newdecls required
#include <sourcemod>
#include <sdktools>

public Plugin myinfo = {
    name = "Strafe Analyzer Local", author = "Strafe Analyzer Local",
    description = "Read-only local training telemetry with server discovery", version = "1.1"
};

// 16-byte header, 64 bytes reserved for the map name, 2048 slots of 24 cells.
// A sequence number at both ends protects the reader against a wrapped slot.
#define MAGIC 0x314C4153
#define ENDPOINT_MAGIC 0x324C4153
#define SLOTS 2048
#define CELLS 24
File output;
ConVar lan, air, gravity, hostIp, hostPort;
char endpointPath[PLATFORM_MAX_PATH], serverAddress[16];
int serverIp, serverPort;
char requestPath[PLATFORM_MAX_PATH], dataPath[PLATFORM_MAX_PATH];
int lease, generation, sequence, owner, fps = -1;
float nextQuery;

public void OnPluginStart() {
    if (GetEngineVersion() != Engine_CSS || !FindCommandLineParam("-insecure") || FindCommandLineParam("-secure")) {
        SetFailState("Local CS:S with -insecure is required");
    }
    lan = FindConVar("sv_lan");
    hostIp = FindConVar("hostip");
    hostPort = FindConVar("hostport");
    if (hostIp == null || hostPort == null) SetFailState("Missing CS:S server address");
    air = FindConVar("sv_airaccelerate");
    gravity = FindConVar("sv_gravity");
    if (lan == null || air == null || gravity == null) SetFailState("Missing CS:S movement convars");
    BuildPath(Path_SM, requestPath, sizeof(requestPath), "data/strafe_local.request");
    BuildPath(Path_SM, dataPath, sizeof(dataPath), "data/strafe_local.bin");
    BuildPath(Path_SM, endpointPath, sizeof(endpointPath), "data/strafe_local.endpoint");
    lan.AddChangeHook(OnServerChanged);
    hostIp.AddChangeHook(OnServerChanged);
    hostPort.AddChangeHook(OnServerChanged);
    CreateTimer(0.25, CheckLease, _, TIMER_REPEAT);
}

// hostip is a decimal representation of an IPv4 address. Keep all 32 bits,
// including when the engine prints an unsigned value above INT_MAX.
int HostAddress() {
    char text[24];
    hostIp.GetString(text, sizeof(text));
    int value;
    for (int i = (text[0] == '-') ? 1 : 0; text[i]; i++) {
        if (!IsCharNumeric(text[i])) return 0;
        value = value * 10 + (text[i] - '0');
    }
    return text[0] == '-' ? -value : value;
}

void Withdraw() {
    CloseFeed();
    lease = 0;
    serverPort = 0;
    if (endpointPath[0] && FileExists(endpointPath)) DeleteFile(endpointPath);
}

void Advertise() {
    Withdraw();
    if (!lan.BoolValue) return;
    int address = HostAddress(), port = hostPort.IntValue;
    if (!address || port < 1 || port > 65535) return;
    File info = OpenFile(endpointPath, "wb");
    if (info == null) return;
    bool ok = info.WriteInt32(ENDPOINT_MAGIC) && info.WriteInt32(address) && info.WriteInt32(port) && info.Flush();
    delete info;
    if (!ok) return;
    serverIp = address;
    serverPort = port;
    Format(serverAddress, sizeof(serverAddress), "%d.%d.%d.%d", address >>> 24, (address >>> 16) & 255,
        (address >>> 8) & 255, address & 255);
    PrintToServer("[Strafe Local] %s:%d", serverAddress, port);
}

public void OnAllPluginsLoaded() { Advertise(); }
public void OnConfigsExecuted() { Advertise(); }
public void OnServerChanged(ConVar cvar, const char[] oldValue, const char[] newValue) { Advertise(); }

void CloseFeed() {
    if (output != null) {
        output.Seek(0, SEEK_SET);
        output.WriteInt32(0);
        delete output;
    }
    owner = 0;
    fps = -1;
    nextQuery = 0.0;
    sequence = 0;
}
public void OnMapEnd() { Withdraw(); }
public void OnPluginEnd() { Withdraw(); }
public void OnClientDisconnect(int client) { if (client == owner) CloseFeed(); }

public Action CheckLease(Handle timer) {
    int id, stamp, magic, address, port;
    if (!serverPort && lan.BoolValue) Advertise();
    if (serverPort && lan.BoolValue && FileExists(requestPath)) {
        File request = OpenFile(requestPath, "rb");
        if (request != null) {
            if (!request.ReadInt32(id) || !request.ReadInt32(stamp) || !request.ReadInt32(magic)
                || !request.ReadInt32(address) || !request.ReadInt32(port)
                || magic != ENDPOINT_MAGIC || address != serverIp || port != serverPort) id = 0;
            delete request;
        }
    }
    int now = GetTime();
    if (stamp > now + 1 || stamp < now - 3 || id < 1) id = 0;
    if (lease != id) { CloseFeed(); lease = id; }
    if (owner && (!IsClientInGame(owner) || !IsPlayerAlive(owner))) CloseFeed();
    return Plugin_Continue;
}

bool LocalPlayerAddress(const char[] ip) {
    // The local client can reach its own server over loopback or the host's LAN interface.
    return StrEqual(ip, "loopback") || StrContains(ip, "127.") == 0 || (serverPort && StrEqual(ip, serverAddress));
}

bool OpenFeed(int client) {
    char ip[64];
    if (!GetClientIP(client, ip, sizeof(ip)) || !LocalPlayerAddress(ip)) return false;
    if (!HasEntProp(client, Prop_Data, "m_vecVelocity")) return false;
    return StartStream(client);
}

bool StartStream(int client) {
    char map[64];
    GetCurrentMap(map, sizeof(map));
    output = OpenFile(dataPath, "wb");
    if (output == null) { SetFailState("Cannot write data/strafe_local.bin"); return false; }
    generation = GetRandomInt(1, 2147483646);
    owner = client;
    if (!output.WriteInt32(MAGIC) || !output.WriteInt32(lease) || !output.WriteInt32(generation)
        || !output.WriteInt32(0) || !output.WriteString(map, true) || !output.Flush()) {
        CloseFeed();
        SetFailState("Cannot write telemetry header");
        return false;
    }
    return true;
}

public void FpsResult(QueryCookie cookie, int client, ConVarQueryResult result, const char[] name, const char[] value, any epoch) {
    if (owner == client && generation == epoch && result == ConVarQuery_Okay) fps = StringToInt(value);
}

// Snapshot immediately before movement. This forward cannot modify the user command.
public void OnPlayerRunCmdPre(int client, int buttons, int impulse, const float vel[3], const float angles[3],
    int weapon, int subtype, int cmdnum, int tickcount, int seed, const int mouse[2]) {
    if (!lease || !lan.BoolValue || cmdnum <= 0 || (owner && owner != client) || !IsClientInGame(client)
        || IsFakeClient(client) || !IsPlayerAlive(client)) return;
    if (!owner && !OpenFeed(client)) return;
    if (GetEngineTime() >= nextQuery) {
        nextQuery = GetEngineTime() + 10.0;
        QueryClientConVar(client, "fps_max", FpsResult, generation);
    }
    float pos[3], velocity[3];
    GetClientAbsOrigin(client, pos);
    GetEntPropVector(client, Prop_Data, "m_vecVelocity", velocity);
    int flags = GetEntityFlags(client);
    WriteTick(cmdnum, buttons, flags, pos, velocity, angles, vel);
}

void WriteTick(int cmdnum, int buttons, int flags, const float pos[3], const float velocity[3], const float angles[3], const float vel[3]) {
    int cells[CELLS];
    cells[0] = ++sequence;
    cells[1] = generation;
    cells[2] = GetGameTickCount();
    cells[3] = cmdnum;
    cells[4] = view_as<int>(GetGameTime());
    cells[5] = view_as<int>(GetTickInterval());
    cells[6] = buttons;
    cells[7] = ((flags & FL_ONGROUND) ? 1 : 0) | ((flags & FL_DUCKING) ? 2 : 0);
    for (int i = 0; i < 3; i++) {
        cells[8+i] = view_as<int>(pos[i]);
        cells[11+i] = view_as<int>(velocity[i]);
        cells[14+i] = view_as<int>(angles[i]);
    }
    cells[17] = view_as<int>(air.FloatValue);
    cells[18] = view_as<int>(gravity.FloatValue);
    cells[19] = view_as<int>(vel[0]);
    cells[20] = view_as<int>(vel[1]);
    cells[21] = fps;
    cells[22] = lease;
    cells[23] = sequence;
    if (!output.Seek(80 + ((sequence-1) % SLOTS) * CELLS * 4, SEEK_SET)
        || !output.Write(cells, CELLS, 4) || !output.Flush()
        || !output.Seek(12, SEEK_SET) || !output.WriteInt32(sequence) || !output.Flush()) {
        CloseFeed();
        SetFailState("Telemetry write failed");
    }
}
