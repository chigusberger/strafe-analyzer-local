// Isolated SRCDS integration fixture only. Never packaged or installed with the product.
#include "../Server/strafe_local.sp"
public void OnMapStart() {
    if (!IsDedicatedServer() || !lan.BoolValue || !FindCommandLineParam("-saltest")) return;
    BuildPath(Path_SM, dataPath, sizeof(dataPath), "data/test_frames.bin");
    lease = 1234567;
    if (!StartStream(0)) return;
    float pos[3] = {128.0, 77.0, 4.0};
    float velocity[3] = {300.0, 400.0, 0.0};
    float angles[3] = {22.0, 179.0, 0.0};
    float movement[3] = {0.0, -450.0, 0.0};
    WriteTick(1, IN_MOVELEFT, FL_ONGROUND, pos, velocity, angles, movement);
    angles[1] = -179.0;
    velocity[2] = 270.0;
    WriteTick(2, IN_MOVELEFT | IN_JUMP, 0, pos, velocity, angles, movement);
    delete output;
    lease = 0;
    PrintToServer("SAL fixture written");
}
