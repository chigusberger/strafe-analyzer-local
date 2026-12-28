#include "sdk+/sdk.h"
#include "zgui/zgui.hh"
#include "sdk+/drawing.h"
#include "sdk+/console.h"

#include "analyzer/TickData.h"
#include "analyzer/History.h"
#include "Servers.h"

#include <exception>
#include <string>

std::vector<Server> AllowedServers::servers;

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

		// CS:S runs as hl2.exe; identify the installed game directory rather
		// than searching the executable filename for the game's display name.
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

	void UnloadCurrentModule(HMODULE module)
	{
		FreeLibraryAndExitThread(module, 0);
	}
}

DWORD WINAPI initialize(void* instance)
{
	const auto module = static_cast<HMODULE>(instance);
	bool hooks_initialized = false;

	// Wait up to 30 seconds for the game's browser module; never wait forever.
	bool browser_ready = false;
	for (int attempt = 0; attempt < 150; ++attempt)
	{
		if (GetModuleHandleA("serverbrowser.dll"))
		{
			browser_ready = true;
			break;
		}
		Sleep(200);
	}

	if (!browser_ready || !IsSupportedGame())
	{
		UnloadCurrentModule(module);
		return 0;
	}

	try
	{
		Indices::Initialize();
		if (!Interfaces::Initialize())
		{
			UnloadCurrentModule(module);
			return 0;
		}

		if (!Hooks::Initialize())
		{
			UnloadCurrentModule(module);
			return 0;
		}
		hooks_initialized = true;

		AllowedServers::Initialize();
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
