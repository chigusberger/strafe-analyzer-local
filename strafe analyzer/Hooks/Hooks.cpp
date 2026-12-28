#include "hooks.h"
#include "../sdk+/drawing.h"

unsigned int get_virtual(void* class_, unsigned int index)
{
	if (!class_)
		return 0;

	const auto vtable = *static_cast<int**>(class_);
	if (!vtable || !vtable[index])
		return 0;

	return static_cast<unsigned int>(vtable[index]);
}

bool Hooks::Initialize()
{
	if (!Interfaces::clientmode || !Interfaces::panel || !Interfaces::surface || !Interfaces::gameui)
		return false;

	const auto CreateMove_target = reinterpret_cast<void*>(get_virtual(Interfaces::clientmode, Indices::create_move_idx));
	const auto PaintTraverse_target = reinterpret_cast<void*>(get_virtual(Interfaces::panel, Indices::paint_traverse_idx));
	const auto LockCursor_target = reinterpret_cast<void*>(get_virtual(Interfaces::surface, Indices::lock_cursor));
	const auto GameUI_target = reinterpret_cast<void*>(get_virtual(Interfaces::gameui, Indices::onconnect));

	if (!CreateMove_target || !PaintTraverse_target || !LockCursor_target || !GameUI_target)
		return false;

	if (MH_Initialize() != MH_OK)
		return false;

	const auto cleanup = []()
	{
		MH_DisableHook(MH_ALL_HOOKS);
		MH_Uninitialize();
	};

	if (MH_CreateHook(CreateMove_target, &CreateMove::Hook, reinterpret_cast<void**>(&CreateMove::CreateMove_original)) != MH_OK ||
		MH_CreateHook(PaintTraverse_target, &PaintTraverse::Hook, reinterpret_cast<void**>(&PaintTraverse::PaintTraverse_original)) != MH_OK ||
		MH_CreateHook(LockCursor_target, &LockCursor::Hook, reinterpret_cast<void**>(&LockCursor::LockCursor_original)) != MH_OK ||
		MH_CreateHook(GameUI_target, &GameUI::Hook, reinterpret_cast<void**>(&GameUI::GameUI_original)) != MH_OK)
	{
		cleanup();
		return false;
	}

	if (MH_EnableHook(MH_ALL_HOOKS) != MH_OK)
	{
		cleanup();
		return false;
	}

	return true;
}

void Hooks::Release()
{
	MH_DisableHook(MH_ALL_HOOKS);
	MH_Uninitialize();

	if (Interfaces::input)
		Interfaces::input->enable_input(true);
}
