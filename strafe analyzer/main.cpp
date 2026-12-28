#include "sdk+/sdk.h"
#include "zgui/zgui.hh"
#include "sdk+/drawing.h"
#include "sdk+/console.h"

#include "analyzer/TickData.h"
#include "analyzer/History.h"

#include <exception>
#include <string>

// Define memory for history vectors
std::vector<TickData> History::tickHist;
std::vector<StrafeData> History::strafeHist;
std::vector<TickData> History::recordedRun;

namespace
{
	bool IsSupportedGame()
	{
		char buffer[MAX_PATH] = {};
		const auto length = GetModuleFileNameA(nullptr, buffer, MAX_PATH);
		if (!length || length >= MAX_PATH)
			return false;

		game = buffer;
		if (game.find("Counter-Strike Source") == std::string::npos &&
			game.find("counter-strike source") == std::string::npos)
		{
			game_engine = -1;
			return false;
		}

		game_engine = ENGINE_CSS;
		return true;
	}

	bool AreGameModulesReady()
	{
		// Wait for the local game modules used by the analyzer, not the
		// optional server-browser UI module.
		return GetModuleHandleA("client.dll") != nullptr &&
			GetModuleHandleA("engine.dll") != nullptr;
	}

	void UnloadCurrentModule(HMODULE module)
	{
		FreeLibraryAndExitThread(module, 0);
	}
}

DWORD WINAPI initialize(void* instance)
{
	const auto module = static_cast<HMODULE>(instance);
	bool hooks_initialized = false;

	bool game_modules_ready = false;
	for (int attempt = 0; attempt < 150; ++attempt)
	{
		if (AreGameModulesReady())
		{
			game_modules_ready = true;
			break;
		}
		Sleep(200);
	}

	if (!game_modules_ready || !IsSupportedGame())
	{
		UnloadCurrentModule(module);
		return 0;
	}

	try
	{
		Indices::Initialize();

		// The client module can be mapped before its interfaces, globals and
		// recv tables are fully initialized. Retry discovery for up to 30s;
		// every failed attempt is fail-closed and installs no hooks.
		bool interfaces_ready = false;
		for (int attempt = 0; attempt < 150; ++attempt)
		{
			if (Interfaces::Initialize())
			{
				interfaces_ready = true;
				break;
			}
			Sleep(200);
		}

		if (!interfaces_ready || !Hooks::Initialize())
		{
			UnloadCurrentModule(module);
			return 0;
		}
		hooks_initialized = true;

		render::setup_fonts();

		zgui::functions.draw_line = render::line_zgui;
		zgui::functions.draw_rect = render::rect_zgui;
		zgui::functions.draw_filled_rect = render::filled_rect_zgui;
		zgui::functions.draw_text = render::text;
		zgui::functions.get_text_size = render::get_text_size;
		zgui::functions.get_frame_time = render::get_frametime;

		while (!GetAsyncKeyState(VK_END))
			std::this_thread::sleep_for(std::chrono::milliseconds(50));
	}
	catch (const std::exception&)
	{
		// Keep C++ exceptions inside the worker thread and release hooks below.
	}
	catch (...)
	{
		// Keep unexpected initialization failures from terminating the game.
	}

	if (hooks_initialized)
	{
		Hooks::Release();
		Sleep(100);
	}

	UnloadCurrentModule(module);
	return 0;
}

BOOL APIENTRY DllMain(void* instance, uintptr_t reason, void* reserved)
{
	if (reason == DLL_PROCESS_ATTACH)
	{
		DisableThreadLibraryCalls(static_cast<HMODULE>(instance));
		if (const auto handle = CreateThread(nullptr, 0, initialize, instance, 0, nullptr))
			CloseHandle(handle);
	}

	return TRUE;
}
