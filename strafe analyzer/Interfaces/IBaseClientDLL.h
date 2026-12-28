#pragma once
#include <cstdint>
#include "../Indices/Indices.h"

class C_BaseEntity;
class DVariant;
class CRecvProxyData;
class RecvProp;
class RecvTable;

typedef C_BaseEntity* (*CreateClientClassFn)(int entnum, int serialNum);
typedef void* (*CreateEventFn)();

typedef void(*RecvVarProxyFn)(const CRecvProxyData* pData, void* pStruct, void* pOut);
typedef void(*DataTableRecvVarProxyFn)(const RecvProp* pProp, void** pOut, void* pData, int objectID);
typedef void(*ArrayLengthRecvProxyFn)(void* pStruct, int objectID, int currentArrayLength);

class RecvProp
{
public:
	char*				    m_pVarName;
	int						m_RecvType;
	int						m_Flags;
	int						m_StringBufferSize;

	bool					m_bInsideArray;

	const void*				m_pExtraData;

	RecvProp*				m_pArrayProp;
	ArrayLengthRecvProxyFn	m_ArrayLengthProxy;

	RecvVarProxyFn			m_ProxyFn;
	DataTableRecvVarProxyFn	m_DataTableProxyFn;

	RecvTable*				m_pDataTable;
	int						m_Offset;

	int						m_ElementStride;
	int						m_nElements;

	const char*				m_pParentArrayPropName;
};

class RecvTable {
public:
	RecvProp*	m_pProps;
	int			m_nProps;
	void*		m_pDecoder;
	char*		m_pNetTableName;
	bool		m_bInitialized;
	bool		m_bInMainList;
};

struct ClientClass
{
	CreateClientClassFn		m_pCreateFn;
	CreateEventFn			m_pCreateEventFn;
	char*					m_pNetworkName;
	RecvTable*				m_pRecvTable;
	ClientClass*			m_pNext;
	int						m_ClassID;
};

class IBaseClientDLL {
public:
	ClientClass* get_client_classes() {
#ifdef _WIN64
		// This CS:S x64 build returns the client-class head as a 32-bit RVA
		// (the implementation loads the low DWORD of its module-relative
		// global pointer). Rebase it before treating it as a process pointer.
		using original_fn = uint32_t(__fastcall*)(IBaseClientDLL*);
		const auto classListRva =
			(*reinterpret_cast<original_fn**>(this))[Indices::get_client_classes](this);
		const auto clientModule = GetModuleHandleA("client.dll");
		if (!clientModule || classListRva == 0 || classListRva >= 0x762000)
			return nullptr;
		return reinterpret_cast<ClientClass*>(
			reinterpret_cast<uintptr_t>(clientModule) + classListRva);
#else
		using original_fn = ClientClass * (__thiscall*)(IBaseClientDLL*);
		return (*reinterpret_cast<original_fn**>(this))[Indices::get_client_classes](this);
#endif
	}
};

class IClientMode
{
public:
};