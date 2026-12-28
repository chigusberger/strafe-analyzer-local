#include "../sdk+/console.h"
#include "hooks.h"

#include "../Analyzer/AnalyzerMath.h"
#include "../Analyzer/AnalyzerInlines.h"

#include "../Analyzer/Features/TickHistory.h"
#include "../Analyzer/Features/SyncTrainer.h"
#include "../Analyzer/Features/ScrollGraph.h"
#include "../Analyzer/Features/RouteTool.h"
#include "../Analyzer/Features/VelocityGraph.h"

#include "../zgui/menu.h"
#include "../zgui/zgui.hh"

void UpdateMenuColorsConverted()
{
	g_menu.colors.perf = zColorToColor(g_menu.strafetrainer.colors.perfColor);
	g_menu.colors.synced = zColorToColor(g_menu.strafetrainer.colors.synced);
	g_menu.colors.notSynced = zColorToColor(g_menu.strafetrainer.colors.notSynced);
	g_menu.colors.lostSpeed = zColorToColor(g_menu.strafetrainer.colors.lostSpeed);
	g_menu.colors.counterStrafe = zColorToColor(g_menu.strafetrainer.colors.counterStrafe);

	g_menu.colors.left = zColorToColor(g_menu.synctrainer.colors.leftDir);
	g_menu.colors.right = zColorToColor(g_menu.synctrainer.colors.rightDir);

	g_menu.colors.pathDefault = zColorToColor(g_menu.routetool.colors.pathDefault);
	g_menu.colors.pathLostSpeed = zColorToColor(g_menu.routetool.colors.pathLostSpeed);
	g_menu.colors.pathOnGround = zColorToColor(g_menu.routetool.colors.pathOnGround);
	g_menu.colors.pathOnCrouch = zColorToColor(g_menu.routetool.colors.pathOnCrouch);
}

#if defined(_M_X64)
bool Hooks::CreateMove::Hook(void* self, float input_sample_frame_time, CUserCmd* cmd)
{
	const bool original_result = CreateMove_original(self, input_sample_frame_time, cmd);
#else
bool __fastcall Hooks::CreateMove::Hook(void* ecx, void* edx, float input_sample_frame_time, CUserCmd* cmd)
{
	const bool original_result = CreateMove_original(input_sample_frame_time, cmd);
#endif

	if (!cmd || !cmd->command_number())
		return original_result;

	player = reinterpret_cast<player_t*>(
		Interfaces::ent_list->get_client_entity(Interfaces::engine->get_local_player()));

	UpdateMenuColorsConverted();

	if (!g_menu.strafetrainer.paused)
	{
		TickHistory::Update(cmd);
		SyncTrainer::Update();
		RouteTool::Update();
	}

	// Preserve the game's original CreateMove result; the analyzer observes
	// commands but must not suppress the engine's movement processing.
	return original_result;
}
