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

	bool IsReadableRange(const void* address, size_t size);

	bool IsExpectedCssClientBuild(HMODULE module)
	{
		if (!module || !IsReadableRange(module, sizeof(IMAGE_DOS_HEADER)))
			return false;

		const auto base = reinterpret_cast<const uint8_t*>(module);
		const auto dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
		if (dos->e_magic != IMAGE_DOS_SIGNATURE ||
			dos->e_lfanew < static_cast<LONG>(sizeof(IMAGE_DOS_HEADER)) ||
			dos->e_lfanew > 0x100000)
			return false;

		const auto ntAddress = base + dos->e_lfanew;
		if (!IsReadableRange(ntAddress, sizeof(IMAGE_NT_HEADERS64)))
			return false;

		const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS64*>(ntAddress);
		return nt->Signature == IMAGE_NT_SIGNATURE &&
			nt->FileHeader.Machine == IMAGE_FILE_MACHINE_AMD64 &&
			nt->FileHeader.TimeDateStamp == kCssClientTimestamp &&
			nt->OptionalHeader.Magic == IMAGE_NT_OPTIONAL_HDR64_MAGIC &&
			nt->OptionalHeader.SizeOfImage == kCssClientImageSize;
	}

	bool IsReadableRange(const void* address, size_t size)
	{
		if (!address || size == 0)
			return false;

		MEMORY_BASIC_INFORMATION info = {};
		if (!VirtualQuery(address, &info, sizeof(info)) || info.State != MEM_COMMIT)
			return false;

		if ((info.Protect & (PAGE_GUARD | PAGE_NOACCESS)) != 0)
			return false;

		const auto begin = reinterpret_cast<uintptr_t>(address);
		const auto regionEnd = reinterpret_cast<uintptr_t>(info.BaseAddress) + info.RegionSize;
		return begin <= regionEnd && size <= regionEnd - begin;
	}

	bool IsExecutableAddress(const void* address)
	{
		if (!IsReadableRange(address, 1))
			return false;

		MEMORY_BASIC_INFORMATION info = {};
		if (!VirtualQuery(address, &info, sizeof(info)))
			return false;

		const DWORD protection = info.Protect & 0xFF;
		return protection == PAGE_EXECUTE || protection == PAGE_EXECUTE_READ ||
			protection == PAGE_EXECUTE_READWRITE || protection == PAGE_EXECUTE_WRITECOPY;
	}

	void LogInterfaceVtable(const char* name, void* object, size_t slotCount)
	{
		char line[256] = {};
		_snprintf_s(line, sizeof(line), _TRUNCATE, "ABI probe %s object=%p", name, object);
		LogMessage(line);

		if (!IsReadableRange(object, sizeof(uintptr_t)))
		{
			_snprintf_s(line, sizeof(line), _TRUNCATE, "ABI probe %s object pointer is not readable", name);
			LogMessage(line);
			return;
		}

		const auto vtable = *reinterpret_cast<uintptr_t**>(object);
		if (!IsReadableRange(vtable, slotCount * sizeof(uintptr_t)))
		{
			_snprintf_s(line, sizeof(line), _TRUNCATE, "ABI probe %s vtable range is not readable", name);
			LogMessage(line);
			return;
		}

		_snprintf_s(line, sizeof(line), _TRUNCATE, "ABI probe %s vtable=%p slots=%zu", name, vtable, slotCount);
		LogMessage(line);

		for (size_t slot = 0; slot < slotCount; ++slot)
		{
			const auto target = reinterpret_cast<void*>(vtable[slot]);
			if (!IsExecutableAddress(target))
				continue;

			HMODULE owner = nullptr;
			if (!GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
				GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
				reinterpret_cast<LPCSTR>(target), &owner))
				owner = nullptr;

			const auto rva = owner
				? reinterpret_cast<uintptr_t>(target) - reinterpret_cast<uintptr_t>(owner)
				: 0;
			char modulePath[MAX_PATH] = {};
			if (owner)
				GetModuleFileNameA(owner, modulePath, MAX_PATH);

			MEMORY_BASIC_INFORMATION allocation = {};
			VirtualQuery(target, &allocation, sizeof(allocation));
			const char* allocationType = (allocation.Type & MEM_IMAGE) ? "IMAGE" :
				(allocation.Type & MEM_MAPPED) ? "MAPPED" :
				(allocation.Type & MEM_PRIVATE) ? "PRIVATE" : "UNKNOWN";

			_snprintf_s(line, sizeof(line), _TRUNCATE,
				"ABI probe %s slot=%zu target=%p owner=%s rva=0x%llX allocBase=%p type=%s protect=0x%lX",
				name, slot, target, owner ? modulePath : "none",
				static_cast<unsigned long long>(rva), allocation.AllocationBase,
				allocationType, static_cast<unsigned long>(allocation.Protect));
			LogMessage(line);

			// Read-only byte capture for executable private allocations. Never call or patch
			// these targets: they may be runtime-generated dispatch thunks.
			if ((allocation.Type & MEM_PRIVATE) != 0 && IsReadableRange(target, 32))
			{
				const auto bytes = reinterpret_cast<const uint8_t*>(target);
				_snprintf_s(line, sizeof(line), _TRUNCATE,
					"ABI probe %s slot=%zu private-code-bytes=%02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X %02X",
					name, slot,
					bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes[6], bytes[7],
					bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15],
					bytes[16], bytes[17], bytes[18], bytes[19], bytes[20], bytes[21], bytes[22], bytes[23],
					bytes[24], bytes[25], bytes[26], bytes[27], bytes[28], bytes[29], bytes[30], bytes[31]);
				LogMessage(line);
			}
		}
	}

#endif
}

bool Interfaces::Initialize()
{
	if (game_engine != ENGINE_CSS)
		return false;

#ifdef _WIN64
	// Reject unknown client builds before invoking any game-provided factory.
	// Interface discovery itself is version-tolerant, but this research build
	// has only been fingerprinted against one exact x64 client image.
	const auto clientModule = GetModuleHandleA("client.dll");
	if (!IsExpectedCssClientBuild(clientModule))
	{
		LogMessage("Unsupported client.dll PE fingerprint; no interface factories were called.");
		return false;
	}
#endif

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
	LogMessage("CS:S x64 client.dll fingerprint validated.");
	LogMessage("Required public interfaces were found.");
	LogInterfaceVtable("VClient", client, 64);
	LogInterfaceVtable("VClientEntityList", ent_list, 32);
	LogInterfaceVtable("VEngineClient", engine, 64);
	LogInterfaceVtable("VGUI_Panel", panel, 64);
	LogInterfaceVtable("VGUI_Surface", surface, 96);
	LogInterfaceVtable("InputSystem", input, 32);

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
