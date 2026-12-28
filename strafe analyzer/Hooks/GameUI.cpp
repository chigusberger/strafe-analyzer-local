#include "hooks.h"
#include "../Servers.h"

void OnConnectToServer(int ip, int connectionPort, int queryPort)
{
	(void)ip;
	(void)connectionPort;
	(void)queryPort;
}

namespace Hooks
{
	namespace GameUI
	{
#if defined(_M_X64)
		void Hook(void* self, const char* game, int IP, int connectionPort, int queryPort)
		{
			GameUI_original(static_cast<IGameUI*>(self), game, IP, connectionPort, queryPort);
#else
		void __stdcall Hook(const char* game, int IP, int connectionPort, int queryPort)
		{
			GameUI_original(Interfaces::gameui, game, IP, connectionPort, queryPort);
#endif
			OnConnectToServer(IP, connectionPort, queryPort);
		}
	}
}
