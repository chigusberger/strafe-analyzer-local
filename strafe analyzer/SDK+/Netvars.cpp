#include "../Interfaces/Interfaces.h"
#include "netvars.h"
#include "fnv1.h"

namespace netvar_manager {
	using netvar_key_value_map = std::unordered_map<uint32_t, uintptr_t>;
	using netvar_table_map = std::unordered_map<uint32_t, netvar_key_value_map>;
	void initialize_props(netvar_table_map& table_map);

	uintptr_t get_net_var(const uint32_t table, const uint32_t prop)
	{
		static netvar_table_map map = {};
		if (map.empty())
			initialize_props(map);

		const auto table_it = map.find(table);
		if (table_it == map.end())
			return 0;

		const auto prop_it = table_it->second.find(prop);
		return prop_it == table_it->second.end() ? 0 : prop_it->second;
	}

	void add_props_for_table(
		netvar_table_map& table_map,
		const uint32_t table_name_hash,
		const std::string& table_name,
		RecvTable* table,
		const bool dump_vars,
		std::map<std::string, std::map<uintptr_t, std::string>>& var_dump,
		const size_t child_offset = 0)
	{
		if (!table || !table->m_pProps || table->m_nProps <= 0)
			return;

		for (int i = 0; i < table->m_nProps; ++i)
		{
			auto& prop = table->m_pProps[i];
			if (!prop.m_pVarName)
				continue;

			const std::string name(prop.m_pVarName);
			if (prop.m_pDataTable && prop.m_nElements > 0)
			{
				if (name.empty() || name.front() != '0')
					add_props_for_table(
						table_map, table_name_hash, table_name, prop.m_pDataTable,
						dump_vars, var_dump, static_cast<size_t>(prop.m_Offset) + child_offset);
			}

			if (name.empty() || name.front() != 'm')
				continue;

			const auto name_hash = fnv::hash(prop.m_pVarName);
			const auto offset = static_cast<uintptr_t>(prop.m_Offset) + child_offset;
			table_map[table_name_hash][name_hash] = offset;

			if (dump_vars)
				var_dump[table_name][offset] = name;
		}
	}

	void initialize_props(netvar_table_map& table_map)
	{
		if (!Interfaces::client)
			return;

		const bool dump_vars = true;
		std::map<std::string, std::map<uintptr_t, std::string>> var_dump;

		for (auto client_class = Interfaces::client->get_client_classes();
			client_class;
			client_class = client_class->m_pNext)
		{
			auto* table = client_class->m_pRecvTable;
			if (!table || !table->m_pNetTableName)
				continue;

			const std::string table_name(table->m_pNetTableName);
			const auto table_name_hash = fnv::hash(table_name.c_str());
			add_props_for_table(table_map, table_name_hash, table_name, table, dump_vars, var_dump);
		}
	}
}
