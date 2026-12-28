#include "hooks.h"

void OnConnectToServer(int ip, int connectionPort, int queryPort)
{
	// Forward game connection notifications unchanged; local analyzer mode
	// does not apply remote server allowlists.
	(void)ip;
	(void)connectionPort;
	(void)queryPort;
}

#if defined(_M_X64)
void Hooks::GameUI::Hook(IGameUI* self, const char* game, int IP, int connectionPort, int queryPort)
{
	GameUI_original(self, game, IP, connectionPort, queryPort);
#else
void __stdcall Hooks::GameUI::Hook(const char* game, int IP, int connectionPort, int queryPort)
{
	GameUI_original(Interfaces::gameui, game, IP, connectionPort, queryPort);
#endif

	OnConnectToServer(IP, connectionPort, queryPort);
}
