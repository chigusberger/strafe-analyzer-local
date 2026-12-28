#include "Interfaces.h"
#include "../SDK+/SDK.h"

#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>

void LogMessage(const char* message);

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
	// These RVAs were derived from the supplied CS:S x64 client.dll build.
	// The PE fingerprint and live vtable checks below make this resolver
	// fail closed when Steam updates the client binary.
	constexpr DWORD kCssClientTimestamp = 0x6B219DAE;
	constexpr DWORD kCssClientImageSize = 0x762000;
	constexpr uintptr_t kClientModeObjectRva = 0x690020;
	constexpr uintptr_t kClientModeVtableRva = 0x479EE8;
	constexpr uintptr_t kCreateMoveRva = 0x0E6C80;
	constexpr uintptr_t kGlobalVarsPointerRva = 0x5B1280;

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
		const auto regionBegin = reinterpret_cast<uintptr_t>(info.BaseAddress);
		const auto regionEnd = regionBegin + info.RegionSize;
		return begin >= regionBegin && begin <= regionEnd && size <= regionEnd - begin;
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

	const auto clientBase = reinterpret_cast<uintptr_t>(clientModule);
	const auto expectedVtable = clientBase + kClientModeVtableRva;
	const auto expectedCreateMove = clientBase + kCreateMoveRva;

	// RTTI and the static initializer identify this ClientModeCSNormal object
	// in this exact client build. Validate both the primary vftable and the
	// CreateMove entry before allowing MinHook to touch the target.
	clientmode = reinterpret_cast<IClientMode*>(clientBase + kClientModeObjectRva);
	if (!IsReadableRange(clientmode, sizeof(uintptr_t)))
		return false;

	const auto clientModeVtable = *reinterpret_cast<uintptr_t**>(clientmode);
	if (!IsReadableRange(clientModeVtable, sizeof(uintptr_t) * (Indices::create_move_idx + 1)) ||
		reinterpret_cast<uintptr_t>(clientModeVtable) != expectedVtable ||
		clientModeVtable[0] != clientBase + 0x1F3DE0 ||
		clientModeVtable[Indices::create_move_idx] != expectedCreateMove)
	{
		clientmode = nullptr;
		LogMessage("ClientModeCSNormal object/vtable validation failed.");
		return false;
	}
	LogMessage("ClientModeCSNormal object and CreateMove slot validated.");

	// CHLClient stores the CGlobalVarsBase pointer supplied during client
	// connection at this RIP-relative global. Its use sites read curtime at
	// +0x0C; the Source layout then places frametime at +0x10 and
	// interval_per_tick at +0x1C.
	const auto globalsSlot = reinterpret_cast<CGlobalVars**>(
		clientBase + kGlobalVarsPointerRva);
	if (!IsReadableRange(globalsSlot, sizeof(*globalsSlot)))
	{
		LogMessage("CGlobalVars pointer slot is not readable.");
		return false;
	}

	globals = *globalsSlot;
	if (!IsReadableRange(globals, 0x20))
	{
		globals = nullptr;
		LogMessage("CGlobalVars pointer is null or unreadable.");
		return false;
	}

	Indices::frame_time = 0x10;
	Indices::interval_per_tick = 0x1C;
	const auto frameTime = globals->frame_time();
	const auto intervalPerTick = globals->interval_per_tick();
	if (!std::isfinite(frameTime) || !std::isfinite(intervalPerTick) ||
		std::fabs(frameTime) > 1.0f ||
		intervalPerTick < 0.001f || intervalPerTick > 0.1f)
	{
		globals = nullptr;
		LogMessage("CGlobalVars timing fields failed sanity checks.");
		return false;
	}
	LogMessage("CGlobalVars pointer and timing fields validated.");

	// Validate the client-class/RecvTable chain before Netvars traverses it.
	// A bad interface slot or mismatched binary must fail initialization,
	// rather than dereferencing an arbitrary address from the game process.
	auto clientClass = client->get_client_classes();
	size_t classCount = 0;
	for (; clientClass && classCount < 1024; ++classCount)
	{
		if (!IsReadableRange(clientClass, sizeof(ClientClass)))
		{
			LogMessage("ClientClass node is not readable.");
			return false;
		}

		char classInfo[256] = {};
		sprintf_s(classInfo, "ClientClass[%zu]: node=%p name=%p recvTable=%p next=%p id=%d",
			classCount, static_cast<const void*>(clientClass),
			static_cast<const void*>(clientClass->m_pNetworkName),
			static_cast<const void*>(clientClass->m_pRecvTable),
			static_cast<const void*>(clientClass->m_pNext), clientClass->m_ClassID);
		LogMessage(classInfo);

		const auto recvTable = clientClass->m_pRecvTable;
		if (recvTable)
		{
			if (!IsReadableRange(recvTable, sizeof(RecvTable)))
			{
				LogMessage("RecvTable pointer is not readable.");
				return false;
			}

			char recvInfo[256] = {};
			sprintf_s(recvInfo, "RecvTable fields: props=%p count=%d decoder=%p name=%p",
				static_cast<const void*>(recvTable->m_pProps), recvTable->m_nProps,
				static_cast<const void*>(recvTable->m_pDecoder),
				static_cast<const void*>(recvTable->m_pNetTableName));
			LogMessage(recvInfo);

			char recvBytes[256] = "RecvTable first 64 bytes:";
			size_t used = strlen(recvBytes);
			const auto rawTable = reinterpret_cast<const uint8_t*>(recvTable);
			for (size_t byte = 0; byte < 64 && used + 4 < sizeof(recvBytes); ++byte)
				used += static_cast<size_t>(sprintf_s(recvBytes + used, sizeof(recvBytes) - used,
					" %02X", rawTable[byte]));
			LogMessage(recvBytes);

			if (recvTable->m_nProps < 0 || recvTable->m_nProps > 4096)
			{
				LogMessage("RecvTable count does not match the legacy layout; x64 netvar traversal is blocked.");
				return false;
			}

			if (recvTable->m_nProps > 0 &&
				(!recvTable->m_pProps || !IsReadableRange(
					recvTable->m_pProps, sizeof(RecvProp) * static_cast<size_t>(recvTable->m_nProps))))
			{
				LogMessage("RecvProp array pointer/size failed validation.");
				return false;
			}

			if (recvTable->m_pNetTableName &&
				!IsReadableRange(recvTable->m_pNetTableName, 1))
			{
				LogMessage("RecvTable name pointer is not readable.");
				return false;
			}
		}

		clientClass = clientClass->m_pNext;
	}
	if (clientClass || classCount == 0 || classCount >= 1024)
	{
		LogMessage("ClientClass chain is empty, unterminated or exceeds the safety limit.");
		return false;
	}
	LogMessage("ClientClass and RecvTable chain validated.");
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
