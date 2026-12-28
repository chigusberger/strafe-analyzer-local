#include "hooks.h"
#include "../Servers.h"

void OnConnectToServer(int ip, int connectionPort, int queryPort)
{
	// Legacy server restriction logic intentionally remains disabled for the
	// local-only fork. The hook is retained to preserve the original ABI point.
	(void)ip;
	(void)connectionPort;
	(void)queryPort;
}

#if defined(_M_X64)
void Hooks::GameUI::Hook(void* self, const char* game, int IP, int connectionPort, int queryPort)
{
	GameUI_original(static_cast<IGameUI*>(self), game, IP, connectionPort, queryPort);
#else
void __stdcall Hooks::GameUI::Hook(const char* game, int IP, int connectionPort, int queryPort)
{
	GameUI_original(Interfaces::gameui, game, IP, connectionPort, queryPort);
#endif

	OnConnectToServer(IP, connectionPort, queryPort);
}
