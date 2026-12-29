#pragma once
#include <windows.h>
#include <SDKDDKVer.h>
#include <string.h>
#include <vadefs.h>
#include <stdio.h>
#include <xstring>
#include <Psapi.h>
#include <thread>
#include <iostream>
#include <algorithm>
#include <functional>
#include <numeric>
#include <string>
#include <vector>
#include <time.h>
#include <winuser.h>
#include <random>
#include <sstream>
#include <fstream>
#include <iomanip>
#include <ctime>
#include <set>
#include <map>
#include <unordered_map>
#include <memory>
#include <thread>
#include <array>
#include <assert.h>
#include <deque>
#include <intrin.h>
#include <atomic>
#include <mutex>
#include <stdint.h>
#include <stdlib.h>
#include <process.h>
#include <Wincon.h>
#include <cstdint>
#include <chrono>
#include <Shlobj.h>
#include <future>
#include <Lmcons.h>
#include <tchar.h>
#include "../Interfaces/IBaseClientDLL.h"

#ifdef _WIN64
// Netvar offsets and the native entity ABI are not validated for this x64 build.
// Return stable neutral storage instead of accidentally treating offset zero as valid.
#define NETVAR(table, prop, func_name, type) \
	type& func_name() { static type unavailable_value{}; return unavailable_value; }

#define NETVAR_PTR(table, prop, func_name, type) \
	type* func_name() { return nullptr; }

#define OFFSET(type, var, offset) \
	type& var() { static type unavailable_value{}; return unavailable_value; }
#else
#define NETVAR(table, prop, func_name, type) \
	type& func_name() { \
		static uintptr_t offset = 0; \
		if (!offset) offset = netvar_manager::get_net_var(fnv::hash(table), fnv::hash(prop)); \
		return *reinterpret_cast<type*>(uintptr_t(this) + offset); \
	}

#define NETVAR_PTR(table, prop, func_name, type) \
	type* func_name() { \
		static uintptr_t offset = 0; \
		if (!offset) offset = netvar_manager::get_net_var(fnv::hash(table), fnv::hash(prop)); \
		return reinterpret_cast<type*>(uintptr_t(this) + offset); \
	}

#define OFFSET(type, var, offset) \
	type& var() { return *reinterpret_cast<type*>(uintptr_t(this) + offset); }
#endif

namespace netvar_manager {
    uintptr_t get_net_var(uint32_t table, uint32_t prop);
}