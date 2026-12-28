#include "hooks.h"

#if defined(_M_X64)
void Hooks::LockCursor::Hook(void* self)
{
	if (game_engine == ENGINE_CSGO && menu_open)
	{
		Interfaces::surface->unlock_cursor();
		return;
	}

	LockCursor_original(static_cast<ISurface*>(self));
}
#else
void __stdcall Hooks::LockCursor::Hook()
{
	if (game_engine == ENGINE_CSGO)
	{
		if (menu_open)
		{
			Interfaces::surface->unlock_cursor();
			return;
		}
		else
			Interfaces::input->enable_input(true);
	}

	LockCursor_original(Interfaces::surface);
}
#endif
