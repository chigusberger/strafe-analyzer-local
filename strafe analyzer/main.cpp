#include "sdk+/sdk.h"
#include "zgui/zgui.hh"
#include "sdk+/drawing.h"
#include "sdk+/console.h"

#include "analyzer/TickData.h"
#include "analyzer/History.h"
#include "Servers.h"

#include <exception>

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
		if (!GetModuleFileNameA(nullptr, buffer, MAX_PATH))
			return false;

		game = buffer;
		const auto separator = game.find_last_of('\\');
		if (separator != std::string::npos)
			game.erase(0, separator + 1);

		if (game.find("Counter-Strike Source") != std::string::npos)
			game_engine = ENGINE_CSS;
		else
			game_engine = -1;

		return game_engine == ENGINE_CSS;
	}

	void ShutdownAndUnload(HMODULE module)
	{
		FreeLibraryAndExitThread(module, 0);
	}
}

DWORD WINAPI initialize(void* instance)
{
	const auto module = static_cast<HMODULE>(instance);

	// Wait a bounded time for the game's browser module; do not hang forever.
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
		ShutdownAndUnload(module);

	try
	{
		Indices::Initialize();
		if (!Interfaces::Initialize())
			ShutdownAndUnload(module);

		if (!Hooks::Initialize())
			ShutdownAndUnload(module);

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

		Hooks::Release();
		Sleep(100);
	}
	catch (const std::exception&)
	{
		// Initialization failures must not escape the worker thread.
		Hooks::Release();
	}
	catch (...)
	{
		Hooks::Release();
	}

	ShutdownAndUnload(module);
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
