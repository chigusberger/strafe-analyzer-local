//#include "../analyzer/config.h"
#include "../Interfaces/Interfaces.h"
#include "../sdk+/drawing.h"
#include "../sdk+/fnv1.h"
#include "../sdk+/utils.hpp"
#include "../zgui/zgui.hh"
#include "../zgui/menu.h"
#include "hooks.h"

#include "../sdk+/console.h"

#include "../Analyzer/Features/StrafeTrainer.h"
#include "../Analyzer/Features/SyncTrainer.h"
#include "../Analyzer/Features/ScrollGraph.h"
#include "../Analyzer/Features/RouteTool.h"
#include "../Analyzer/Features/VelocityGraph.h"

namespace Hooks
{
	namespace PaintTraverse
	{
#if defined(_M_X64)
		void Hook(void* self, unsigned int panel, bool force_repaint, bool allow_force)
		{
			PaintTraverse_original(static_cast<IPanel*>(self), panel, force_repaint, allow_force);
#else
		void __stdcall Hook(unsigned int panel, bool force_repaint, bool allow_force)
		{
			PaintTraverse_original(Interfaces::panel, panel, force_repaint, allow_force);
#endif
			const auto panel_name = Interfaces::panel->get_panel_name(panel);
			if (!panel_name)
				return;

			switch (fnv::hash(panel_name))
			{
			case fnv::hash("MatSystemTopPanel"):
				StrafeTrainer::Paint();
				SyncTrainer::Paint();
				ScrollGraph::Paint();
				VelocityGraph::Paint();
				RouteTool::Paint();
				break;

			case fnv::hash("FocusOverlayPanel"):
				g_menu.Render(game.c_str());
				Interfaces::input->enable_input(!menu_open);
				break;

			default:
				break;
			}
		}
	}
}
