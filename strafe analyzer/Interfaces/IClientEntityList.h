#pragma once

class IClientEntity;

class IClientEntityList
{
public:
	IClientEntity* get_client_entity(int idx)
	{
#ifdef _WIN64
		// The native entity-list vtable slot has not been validated.
		(void)idx;
		return nullptr;
#else
		using original_fn = IClientEntity * (__thiscall*)(IClientEntityList*, int);
		return (*reinterpret_cast<original_fn**>(this))[3](this, idx);
#endif
	}
};
