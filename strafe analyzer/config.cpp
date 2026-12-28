#include "config.h"

#include "nlohmann/json.hpp"
#include "zgui/Menu.h"

#include <Windows.h>
#include <filesystem>
#include <fstream>
#include <string>

using jsonf = nlohmann::json;

namespace
{
	template <typename T>
	void read_value(const jsonf& source, const char* key, T& target)
	{
		if (!source.is_object() || !source.contains(key))
			return;
		try
		{
			target = source.at(key).get<T>();
		}
		catch (const jsonf::exception&)
		{
			// Keep the in-code default when a field is missing or malformed.
		}
	}

	template <typename Color>
	jsonf write_color(const Color& value)
	{
		return jsonf{ {"r", value.r}, {"g", value.g}, {"b", value.b}, {"a", value.a} };
	}

	template <typename Color>
	void read_color(const jsonf& source, Color& target)
	{
		read_value(source, "r", target.r);
		read_value(source, "g", target.g);
		read_value(source, "b", target.b);
		read_value(source, "a", target.a);
	}

	template <typename Color>
	void load_color(const jsonf& source, const char* key, Color& target)
	{
		if (source.is_object() && source.contains(key) && source.at(key).is_object())
			read_color(source.at(key), target);
	}

	std::filesystem::path config_file(const std::string& directory, const std::string& name)
	{
		std::string safe_name = std::filesystem::path(name).filename().string();
		if (safe_name.empty())
			safe_name = "default";
		if (safe_name.size() < 5 || safe_name.substr(safe_name.size() - 5) != ".json")
			safe_name += ".json";
		return std::filesystem::path(directory) / safe_name;
	}
}

c_config::c_config()
{
	char local_app_data[MAX_PATH] = {};
	const auto length = GetEnvironmentVariableA("LOCALAPPDATA", local_app_data, MAX_PATH);
	if (length > 0 && length < MAX_PATH)
		directory_path = (std::filesystem::path(local_app_data) / "StrafeAnalyzerLocal" / "Config").string();
	else
		directory_path = (std::filesystem::temp_directory_path() / "StrafeAnalyzerLocal" / "Config").string();

	// Avoid filesystem writes during DLL static initialization.
}

void c_config::refresh()
{
	csettings.config_list.clear();
	std::error_code error;
	std::filesystem::create_directories(directory_path, error);
	if (error)
	{
		csettings.config_list.emplace_back("default");
		return;
	}

	for (const auto& entry : std::filesystem::directory_iterator(directory_path, error))
	{
		if (error)
			break;
		if (entry.is_regular_file(error) && entry.path().extension() == ".json")
			csettings.config_list.emplace_back(entry.path().stem().string());
	}

	if (csettings.config_list.empty())
		csettings.config_list.emplace_back("default");
}

void c_config::save(const std::string name)
{
	std::error_code error;
	std::filesystem::create_directories(directory_path, error);
	if (error)
		return;

	jsonf root;
	root["version"] = 1;

	auto& st = root["strafetrainer"];
	st["enabled"] = g_menu.strafetrainer.enabled;
	st["smooth"] = g_menu.strafetrainer.smooth;
	st["strafeTrainerStats"] = g_menu.strafetrainer.strafeTrainerStats;
	st["invertDir"] = g_menu.strafetrainer.invertDir;
	st["dataWidth"] = g_menu.strafetrainer.dataWidth;
	st["dataHeight"] = g_menu.strafetrainer.dataHeight;
	st["historySize"] = g_menu.strafetrainer.historySize;
	st["speedLossTolerance"] = g_menu.strafetrainer.speedLossTolerance;
	st["lineSize"] = g_menu.strafetrainer.lineSize;
	st["centered"] = g_menu.strafetrainer.centered;
	st["xOffset"] = g_menu.strafetrainer.xOffset;
	st["yOffset"] = g_menu.strafetrainer.yOffset;
	st["graphType"] = g_menu.strafetrainer.graphType;
	st["colors"] = {
		{"perfColor", write_color(g_menu.strafetrainer.colors.perfColor)},
		{"synced", write_color(g_menu.strafetrainer.colors.synced)},
		{"notSynced", write_color(g_menu.strafetrainer.colors.notSynced)},
		{"counterStrafe", write_color(g_menu.strafetrainer.colors.counterStrafe)},
		{"lostSpeed", write_color(g_menu.strafetrainer.colors.lostSpeed)}
	};

	auto& sync = root["synctrainer"];
	sync["enabled"] = g_menu.synctrainer.enabled;
	sync["statistics"] = g_menu.synctrainer.statistics;
	sync["strafeHistorySize"] = g_menu.synctrainer.strafeHistorySize;
	sync["colors"] = {
		{"leftDir", write_color(g_menu.synctrainer.colors.leftDir)},
		{"rightDir", write_color(g_menu.synctrainer.colors.rightDir)}
	};

	root["scrollgraph"] = {
		{"enabled", g_menu.scrollgraph.enabled},
		{"centered", g_menu.scrollgraph.centered}
	};
	root["velocitygraph"] = {
		{"enabled", g_menu.velocitygraph.enabled},
		{"centered", g_menu.velocitygraph.centered}
	};

	auto& route = root["routetool"];
	route["menuEnabled"] = g_menu.routetool.menu.enabled;
	route["drawEnabled"] = g_menu.routetool.draw.enabled;
	route["pathType"] = g_menu.routetool.draw.pathType;
	route["showSpeedLoss"] = g_menu.routetool.showSpeedLoss;
	route["drawDistance"] = g_menu.routetool.drawDistance;
	route["lineSize"] = g_menu.routetool.lineSize;
	route["colors"] = {
		{"pathDefault", write_color(g_menu.routetool.colors.pathDefault)},
		{"pathLostSpeed", write_color(g_menu.routetool.colors.pathLostSpeed)},
		{"pathOnGround", write_color(g_menu.routetool.colors.pathOnGround)},
		{"pathOnCrouch", write_color(g_menu.routetool.colors.pathOnCrouch)}
	};

	const auto path = config_file(directory_path, name);
	std::ofstream output(path, std::ios::out | std::ios::trunc);
	if (!output.is_open())
		return;
	output << root.dump(4);
	output.flush();
	if (output.good())
	{
		csettings.config_name = path.stem().string();
		refresh();
	}
}

void c_config::load(const std::string name)
{
	const auto path = config_file(directory_path, name);
	std::error_code error;
	std::filesystem::create_directories(directory_path, error);
	if (error)
		return;

	if (!std::filesystem::exists(path, error))
	{
		save(name);
		return;
	}

	std::ifstream input(path);
	if (!input.is_open())
		return;

	jsonf root;
	try
	{
		input >> root;
	}
	catch (const jsonf::exception&)
	{
		return;
	}
	if (!root.is_object())
		return;

	if (root.contains("strafetrainer") && root["strafetrainer"].is_object())
	{
		const auto& st = root["strafetrainer"];
		read_value(st, "enabled", g_menu.strafetrainer.enabled);
		read_value(st, "smooth", g_menu.strafetrainer.smooth);
		read_value(st, "strafeTrainerStats", g_menu.strafetrainer.strafeTrainerStats);
		read_value(st, "invertDir", g_menu.strafetrainer.invertDir);
		read_value(st, "dataWidth", g_menu.strafetrainer.dataWidth);
		read_value(st, "dataHeight", g_menu.strafetrainer.dataHeight);
		read_value(st, "historySize", g_menu.strafetrainer.historySize);
		read_value(st, "speedLossTolerance", g_menu.strafetrainer.speedLossTolerance);
		read_value(st, "lineSize", g_menu.strafetrainer.lineSize);
		read_value(st, "centered", g_menu.strafetrainer.centered);
		read_value(st, "xOffset", g_menu.strafetrainer.xOffset);
		read_value(st, "yOffset", g_menu.strafetrainer.yOffset);
		read_value(st, "graphType", g_menu.strafetrainer.graphType);
		if (st.contains("colors") && st["colors"].is_object())
		{
			const auto& colors = st["colors"];
			load_color(colors, "perfColor", g_menu.strafetrainer.colors.perfColor);
			load_color(colors, "synced", g_menu.strafetrainer.colors.synced);
			load_color(colors, "notSynced", g_menu.strafetrainer.colors.notSynced);
			load_color(colors, "counterStrafe", g_menu.strafetrainer.colors.counterStrafe);
			load_color(colors, "lostSpeed", g_menu.strafetrainer.colors.lostSpeed);
		}
	}

	if (root.contains("synctrainer") && root["synctrainer"].is_object())
	{
		const auto& sync = root["synctrainer"];
		read_value(sync, "enabled", g_menu.synctrainer.enabled);
		read_value(sync, "statistics", g_menu.synctrainer.statistics);
		read_value(sync, "strafeHistorySize", g_menu.synctrainer.strafeHistorySize);
		if (sync.contains("colors") && sync["colors"].is_object())
		{
			const auto& colors = sync["colors"];
			load_color(colors, "leftDir", g_menu.synctrainer.colors.leftDir);
			load_color(colors, "rightDir", g_menu.synctrainer.colors.rightDir);
		}
	}

	if (root.contains("scrollgraph") && root["scrollgraph"].is_object())
	{
		read_value(root["scrollgraph"], "enabled", g_menu.scrollgraph.enabled);
		read_value(root["scrollgraph"], "centered", g_menu.scrollgraph.centered);
	}
	if (root.contains("velocitygraph") && root["velocitygraph"].is_object())
	{
		read_value(root["velocitygraph"], "enabled", g_menu.velocitygraph.enabled);
		read_value(root["velocitygraph"], "centered", g_menu.velocitygraph.centered);
	}

	if (root.contains("routetool") && root["routetool"].is_object())
	{
		const auto& route = root["routetool"];
		read_value(route, "menuEnabled", g_menu.routetool.menu.enabled);
		read_value(route, "drawEnabled", g_menu.routetool.draw.enabled);
		read_value(route, "pathType", g_menu.routetool.draw.pathType);
		read_value(route, "showSpeedLoss", g_menu.routetool.showSpeedLoss);
		read_value(route, "drawDistance", g_menu.routetool.drawDistance);
		read_value(route, "lineSize", g_menu.routetool.lineSize);
		if (route.contains("colors") && route["colors"].is_object())
		{
			const auto& colors = route["colors"];
			load_color(colors, "pathDefault", g_menu.routetool.colors.pathDefault);
			load_color(colors, "pathLostSpeed", g_menu.routetool.colors.pathLostSpeed);
			load_color(colors, "pathOnGround", g_menu.routetool.colors.pathOnGround);
			load_color(colors, "pathOnCrouch", g_menu.routetool.colors.pathOnCrouch);
		}
	}

	csettings.config_name = path.stem().string();
	refresh();
}

c_config g_config;
