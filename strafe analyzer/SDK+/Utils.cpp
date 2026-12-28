#include "utils.hpp"
c_utils g_utils;

uintptr_t c_utils::find_signature(const char* module, const char* signature)
{
	const char* pat = signature;
	uintptr_t firstmatch = 0;
	uintptr_t rangestart = reinterpret_cast<uintptr_t>(GetModuleHandleA(module));
	MODULEINFO miModInfo;

	GetModuleInformation(GetCurrentProcess(), reinterpret_cast<HMODULE>(rangestart), &miModInfo, sizeof(MODULEINFO));

	uintptr_t rangeEnd = rangestart + miModInfo.SizeOfImage;

	for (uintptr_t pCur = rangestart; pCur < rangeEnd; pCur++)
	{
		if (!*pat)
			return firstmatch;

		if (*reinterpret_cast<const BYTE*>(pat) == '\?' || *reinterpret_cast<BYTE*>(pCur) == GET_BYTE(pat))
		{
			if (!firstmatch)
				firstmatch = pCur;

			if (!pat[2])
				return firstmatch;

			if (*reinterpret_cast<const WORD*>(pat) == '\?\?' || *(PBYTE)pat != '\?')
				pat += 3;

			else
				pat += 2;
		}
		else
		{
			pat = signature;
			firstmatch = 0;
		}
	}

	return 0u;
}

