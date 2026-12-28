#pragma once
#include <cstddef>
#include <cstdio>
#include <string>
#include <Windows.h>

#include "IBaseClientDLL.h"
#include "IClientEntityList.h"
#include "IVEngineClient.h"
#include "IPanel.h"
#include "ISurface.h"
#include "IConVar.h"
#include "IInputSystem.h"
#include "IVDebugOverlay.h"
#include "CUserCmd.h"
#include "CGlobalVars.h"
#include "IGameUI.h"

namespace Interfaces
{
	template< typename T >
	T* seek_interface(char* mod, char* interf, bool print = false, bool seek = true)
	{
		const auto module = GetModuleHandleA(mod);
		if (!module)
			return nullptr;

		using CreateInterfaceFn = T * (*)(const char*, int);
		const auto create_interface = reinterpret_cast<CreateInterfaceFn>(
			GetProcAddress(module, "CreateInterface"));
		if (!create_interface)
			return nullptr;

		std::string version_prefix = "0";
		if (seek)
		{
			for (int i = 0; i <= 99; ++i)
			{
				std::string interface_name = interf;
				interface_name += version_prefix;
				interface_name += std::to_string(i);

				if (auto* result = create_interface(interface_name.c_str(), 0))
				{
					if (print)
						std::printf(" -- Found interface pointer for '%s' ==> 0x%p\n", interface_name.c_str(), result);
					return result;
				}

				if (i == 99 && version_prefix == "0")
				{
					version_prefix = "00";
					i = -1;
				}
			}
			return nullptr;
		}

		auto* result = create_interface(interf, 0);
		if (print && result)
			std::printf(" -- Found interface pointer for '%s' ==> 0x%p\n", interf, result);
		return result;
	}

	extern IBaseClientDLL* client;
	extern IVEngineClient* engine;
	extern IClientEntityList* ent_list;
	extern IPanel* panel;
	extern ISurface* surface;
	extern IClientMode* clientmode;
	extern CGlobalVars* globals;
	extern IConVar* convar;
	extern IInputSystem* input;
	extern IVDebugOverlay* debugoverlay;
	extern IGameUI* gameui;

	bool Initialize();
}
