#include "SyncTrainer.h"

#include "../AnalyzerEnums.h"
#include "../AnalyzerInlines.h"
#include "../AnalyzerMath.h"
#include "../History.h"

#include "../../sdk+/sdk.h"
#include "../../zgui/menu.h"
#include "../../sdk+/drawing.h"
#include "../../sdk+/color.h"
#include "../../sdk+/console.h"

#include <algorithm>
#include <sstream>
#include <iomanip>

#pragma region Templates
template <typename T>
void pop_front(std::vector<T>& v)
{
	if (!v.empty())
		v.erase(v.begin());
}

template <typename T>
std::string to_string_with_precision(const T a_value, const int n = 6)
{
	std::ostringstream out;
	out.precision(n);
	out << std::fixed << a_value;
	return out.str();
}
#pragma endregion

namespace SyncTrainer
{
	void Update()
	{
		if (!g_menu.synctrainer.enabled || History::tickHist.empty())
			return;

		const TickData& curTick = History::tickHist.back();
		if (curTick.latencyAmount == 999999)
			return;

		StrafeData newStrafe;
		newStrafe.strafeNum = curTick.curStrafes;
		newStrafe.jumpNum = curTick.curJumps;
		newStrafe.latencyAmount = curTick.latencyAmount;
		History::strafeHist.push_back(newStrafe);

		// Keep the newest N results. The previous subtraction-based loop had
		// a negative bound and therefore never removed excess history entries.
		const int configured_limit = g_menu.synctrainer.strafeHistorySize > 0 ? g_menu.synctrainer.strafeHistorySize : 0;
		const auto history_limit = static_cast<size_t>(configured_limit);
		while (History::strafeHist.size() > history_limit)
			pop_front(History::strafeHist);
	}

	void Paint()
	{
		if (!g_menu.synctrainer.enabled)
			return;

		int screenWidth = 0, screenHeight = 0;
		Interfaces::engine->get_screen_size(screenWidth, screenHeight);

		if (!History::strafeHist.empty())
		{
			for (size_t i = 0; i < History::strafeHist.size(); ++i)
			{
				color tempColor;

				if (History::strafeHist[i].jumpNum % 2 == 0)
					tempColor = g_menu.colors.left;
				else
					tempColor = g_menu.colors.right;

				const int xPos = static_cast<int>(0.75 * screenWidth);
				const int yPos = 40 + static_cast<int>(i * 25);

				if (History::strafeHist[i].latencyAmount > 0)
				{
					render::s_text(xPos, yPos, tempColor, render::moon_font, false, "Jump #"
						+ std::to_string(History::strafeHist[i].jumpNum) + " Strafe #"
						+ std::to_string(History::strafeHist[i].strafeNum) + " Late by "
						+ to_string_with_precision(std::fabs(History::strafeHist[i].latencyAmount), 0) + "t");
				}
				else if (History::strafeHist[i].latencyAmount < 0)
				{
					render::s_text(xPos, yPos, tempColor, render::moon_font, false, "Jump #"
						+ std::to_string(History::strafeHist[i].jumpNum) + " Strafe #"
						+ std::to_string(History::strafeHist[i].strafeNum) + " Early by "
						+ to_string_with_precision(std::fabs(History::strafeHist[i].latencyAmount), 0) + "t");
				}
				else
				{
					render::s_text(xPos, yPos, tempColor, render::moon_font, false, "Jump #"
						+ std::to_string(History::strafeHist[i].jumpNum) + " Strafe #"
						+ std::to_string(History::strafeHist[i].strafeNum) + " Perf!:) ");
				}
			}
		}
	}
}
