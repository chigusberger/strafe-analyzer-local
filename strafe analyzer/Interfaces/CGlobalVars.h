#pragma once
#include <cstdint>
#include "../Indices/Indices.h"

class CGlobalVars {
public:
	float frame_time()
	{
#ifdef _WIN64
		// x64 CGlobalVars field offsets are not validated for this runtime build.
		return 0.0f;
#else
		return *reinterpret_cast<float*>(uintptr_t(this) + Indices::frame_time);
#endif
	}

	float interval_per_tick()
	{
#ifdef _WIN64
		return 0.0f;
#else
		return *reinterpret_cast<float*>(uintptr_t(this) + Indices::interval_per_tick);
#endif
	}
};
