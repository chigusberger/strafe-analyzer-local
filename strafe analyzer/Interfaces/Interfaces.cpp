#include "Interfaces.h"
#include "../SDK+/SDK.h"

IBaseClientDLL* Interfaces::client = nullptr;
IVEngineClient* Interfaces::engine = nullptr;
IClientEntityList* Interfaces::ent_list = nullptr;
IPanel* Interfaces::panel = nullptr;
ISurface* Interfaces::surface = nullptr;
IClientMode* Interfaces::clientmode = nullptr;
CGlobalVars* Interfaces::globals = nullptr;
IConVar* Interfaces::convar = nullptr;
IInputSystem* Interfaces::input = nullptr;
IVDebugOverlay* Interfaces::debugoverlay = nullptr;
IGameUI* Interfaces::gameui = nullptr;

bool Interfaces::Initialize()
{
	if (game_engine != ENGINE_CSS)
		return false;

#ifdef _WIN64
	// The legacy interface/global discovery below was written for the x86
	// Source client (absolute-address operands and 32-bit object layouts).
	// Do not run it against CS:S x64 until its signatures, vtable slots and
	// structure offsets have been verified against the installed x64 binaries.
	return false;
#else
	client = seek_interface<IBaseClientDLL>("client.dll", "VClient");
	ent_list = seek_interface<IClientEntityList>("client.dll", "VClientEntityList");
	engine = seek_interface<IVEngineClient>("engine.dll", "VEngineClient");
	panel = seek_interface<IPanel>("vgui2.dll", "VGUI_Panel");
	surface = seek_interface<ISurface>("vguimatsurface.dll", "VGUI_Surface");
	convar = seek_interface<IConVar>("materialsystem.dll", "VEngineCvar");
	debugoverlay = seek_interface<IVDebugOverlay>("engine.dll", "VDebugOverlay");
	input = seek_interface<IInputSystem>("inputsystem.dll", "InputSystemVersion");
	gameui = seek_interface<IGameUI>("gameui.dll", "GameUI");

	// These interfaces are dereferenced by the hooks and feature update paths.
	if (!client || !ent_list || !engine || !panel || !surface || !input || !gameui)
		return false;

	const auto client_vtable = *reinterpret_cast<uintptr_t**>(client);
	if (!client_vtable || !client_vtable[10])
		return false;

	clientmode = **reinterpret_cast<IClientMode***>(
		static_cast<DWORD_PTR>(client_vtable[10]) + 0x5);
	if (!clientmode)
		return false;

	const auto init_address = static_cast<DWORD_PTR>(client_vtable[0]);
	if (!init_address)
		return false;

	for (uintptr_t offset = 0; offset <= 0xFF; ++offset)
	{
		if (*reinterpret_cast<PBYTE>(init_address + offset) == 0xA3)
		{
			globals = reinterpret_cast<CGlobalVars*>(
				*reinterpret_cast<uintptr_t*>(*reinterpret_cast<uintptr_t*>(init_address + offset + 1)));
			break;
		}
	}

	if (!globals)
		return false;

	// Do not alter sv_cheats, sv_lan, or connection state automatically.
	// The user configures a local/insecure training session explicitly.
	return true;
#endif
}
