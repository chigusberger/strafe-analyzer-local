#include "sdk+/sdk.h"
#include "zgui/zgui.hh"
#include "sdk+/drawing.h"
#include "sdk+/console.h"

#include "analyzer/TickData.h"
#include "analyzer/History.h"

#include <exception>
#include <string>
#include <cstdio>


void LogMessage(const char* message)
{
	if (!message)
		return;

	char localAppData[MAX_PATH] = {};
	const auto length = GetEnvironmentVariableA("LOCALAPPDATA", localAppData, MAX_PATH);
	if (!length || length >= MAX_PATH)
		return;

	char appDirectory[MAX_PATH] = {};
	char logDirectory[MAX_PATH] = {};
	char logPath[MAX_PATH] = {};
	sprintf_s(appDirectory, "%s\\StrafeAnalyzerLocal", localAppData);
	sprintf_s(logDirectory, "%s\\Logs", appDirectory);
	sprintf_s(logPath, "%s\\analyzer.log", logDirectory);
	CreateDirectoryA(appDirectory, nullptr);
	CreateDirectoryA(logDirectory, nullptr);

	const auto file = CreateFileA(logPath, FILE_APPEND_DATA,
		FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS,
		FILE_ATTRIBUTE_NORMAL, nullptr);
	if (file == INVALID_HANDLE_VALUE)
		return;

	SYSTEMTIME now = {};
	GetLocalTime(&now);
	char line[1200] = {};
	const auto written = sprintf_s(line,
		"[%04u-%02u-%02u %02u:%02u:%02u.%03u] %s\r\n",
		now.wYear, now.wMonth, now.wDay, now.wHour, now.wMinute,
		now.wSecond, now.wMilliseconds, message);
	if (written > 0)
	{
		DWORD bytesWritten = 0;
		WriteFile(file, line, static_cast<DWORD>(written), &bytesWritten, nullptr);
	}
	CloseHandle(file);
}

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
			GetModuleHandleA("engine.dll") != nullptr &&
			GetModuleHandleA("vgui2.dll") != nullptr &&
			GetModuleHandleA("vguimatsurface.dll") != nullptr &&
			GetModuleHandleA("vstdlib.dll") != nullptr &&
			GetModuleHandleA("inputsystem.dll") != nullptr;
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
	LogMessage("Analyzer DLL worker started.");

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

#ifdef _WIN64
		// x64 interface factories are available once all required modules are
		// mapped. Initialize exactly once: the current build deliberately
		// refuses hook activation, so retrying only repeats diagnostics.
		const bool interfaces_ready = Interfaces::Initialize();
#else
		// On the legacy x86 path, interfaces can become available shortly
		// after the core modules are mapped; retain the bounded retry.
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
#endif

		if (!interfaces_ready)
		{
			#ifdef _WIN64
			LogMessage("x64 safe-mode initialization stopped; no hooks were installed.");
#else
			LogMessage("Interface discovery timed out; no hooks were installed.");
#endif
			UnloadCurrentModule(module);
			return 0;
		}

		if (!Hooks::Initialize())
		{
			LogMessage("Hook initialization failed; no hooks were left enabled.");
			UnloadCurrentModule(module);
			return 0;
		}
		hooks_initialized = true;
		LogMessage("Interfaces and hooks initialized successfully.");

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
