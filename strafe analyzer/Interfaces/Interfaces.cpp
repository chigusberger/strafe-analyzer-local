#include "Interfaces.h"

void LogMessage(const char* message);
#include "../SDK+/SDK.h"

#include <cmath>
#include <cstdint>
#include <cstring>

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

namespace
{
#ifdef _WIN64
	constexpr DWORD kCssClientTimestamp = 0x6B219DAE;
	constexpr DWORD kCssClientImageSize = 0x762000;

	bool IsExpectedCssClientBuild(HMODULE module)
	{
		if (!module)
			return false;

		const auto dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(module);
		if (dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew <= 0)
			return false;

		const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS64*>(
			reinterpret_cast<const uint8_t*>(module) + dos->e_lfanew);

		return nt->Signature == IMAGE_NT_SIGNATURE &&
			nt->FileHeader.Machine == IMAGE_FILE_MACHINE_AMD64 &&
			nt->FileHeader.TimeDateStamp == kCssClientTimestamp &&
			nt->OptionalHeader.Magic == IMAGE_NT_OPTIONAL_HDR64_MAGIC &&
			nt->OptionalHeader.SizeOfImage == kCssClientImageSize;
	}

#endif
}

bool Interfaces::Initialize()
{
	if (game_engine != ENGINE_CSS)
		return false;

	client = seek_interface<IBaseClientDLL>("client.dll", "VClient");
	ent_list = seek_interface<IClientEntityList>("client.dll", "VClientEntityList");
	engine = seek_interface<IVEngineClient>("engine.dll", "VEngineClient");
	panel = seek_interface<IPanel>("vgui2.dll", "VGUI_Panel");
	surface = seek_interface<ISurface>("vguimatsurface.dll", "VGUI_Surface");
	convar = seek_interface<IConVar>("vstdlib.dll", "VEngineCvar");
	debugoverlay = seek_interface<IVDebugOverlay>("engine.dll", "VDebugOverlay");
	input = seek_interface<IInputSystem>("inputsystem.dll", "InputSystemVersion");

	// These interfaces are dereferenced by hooks and feature update paths.
	if (!client || !ent_list || !engine || !panel || !surface || !input || !convar)
		return false;

#ifdef _WIN64
	const auto clientModule = GetModuleHandleA("client.dll");
	if (!IsExpectedCssClientBuild(clientModule))
	{
		LogMessage("Unsupported client.dll PE fingerprint; x64 resolver refused to continue.");
		return false;
	}

	LogMessage("CS:S x64 client.dll fingerprint validated.");
	LogMessage("Required public interfaces were found.");
	LogMessage("x64 hooks remain disabled: ClientMode, CUserCmd, RecvProp, entity and VGUI ABI validation is incomplete.");
	LogMessage("Safe mode: no hooks installed; unloading analyzer DLL.");
	return false;

#else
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
#endif

	// Do not alter sv_cheats, sv_lan, or connection state automatically.
	// The user configures a local/insecure training session explicitly.
	return true;
}
