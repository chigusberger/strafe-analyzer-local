#pragma once
#include "../Interfaces/Interfaces.h"
#include "../minhook/minhook.h"
#include "../sdk+/Entity.h"
#include "../sdk+/sdk.h"

namespace Hooks
{
	bool Initialize();
	void Release();

	namespace CreateMove
	{
#if defined(_M_X64)
		// x64 Windows has one calling convention. The hooked member function's
		// this pointer is an ordinary first argument (RCX).
		using CreateMove_fn = bool(*)(void*, float, CUserCmd*);
		inline CreateMove_fn CreateMove_original = nullptr;
		bool Hook(void* self, float input_sample_frame_time, CUserCmd* cmd);
#else
		using CreateMove_fn = bool(__stdcall*)(float, CUserCmd*);
		inline CreateMove_fn CreateMove_original = nullptr;
		bool __fastcall Hook(void* ecx, void* edx, float input_sample_frame_time, CUserCmd* cmd);
#endif
	};

	namespace PaintTraverse
	{
		using PaintTraverse_fn = void(__thiscall*)(IPanel*, unsigned int, bool, bool);
		inline PaintTraverse_fn PaintTraverse_original = nullptr;
#if defined(_M_X64)
		void Hook(IPanel* self, unsigned int panel, bool force_repaint, bool allow_force);
#else
		void __stdcall Hook(unsigned int panel, bool force_repaint, bool allow_force);
#endif
	};

	namespace LockCursor
	{
		using LockCursor_fn = void(__thiscall*)(ISurface*);
		inline LockCursor_fn LockCursor_original = nullptr;
#if defined(_M_X64)
		void Hook(ISurface* self);
#else
		void __stdcall Hook();
#endif
	}

	namespace GameUI
	{
		using GameUI_fn = void(__thiscall*)(IGameUI*, const char*, int, int, int);
		inline GameUI_fn GameUI_original = nullptr;
#if defined(_M_X64)
		void Hook(IGameUI* self, const char* game, int IP, int connectionPort, int queryPort);
#else
		void __stdcall Hook(const char* game, int IP, int connectionPort, int queryPort);
#endif
	};
}
