#pragma once
#include <cstddef>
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

#ifdef _WIN64
// MSVC x64 layout derived from the native Source RecvProp/RecvTable/
// ClientClass declarations and checked against the supplied runtime dump.
// Keep these assertions close to the declarations: any ABI drift must fail
// the build rather than silently corrupt netvar traversal.
static_assert(offsetof(RecvProp, m_pVarName) == 0x00);
static_assert(offsetof(RecvProp, m_RecvType) == 0x08);
static_assert(offsetof(RecvProp, m_pExtraData) == 0x18);
static_assert(offsetof(RecvProp, m_pArrayProp) == 0x20);
static_assert(offsetof(RecvProp, m_pArrayDataTable) == 0x40); // intentionally absent in this SDK variant
static_assert(offsetof(RecvProp, m_pDataTable) == 0x40);
static_assert(offsetof(RecvProp, m_Offset) == 0x48);
static_assert(offsetof(RecvProp, m_ElementStride) == 0x4C);
static_assert(offsetof(RecvProp, m_nElements) == 0x50);
static_assert(offsetof(RecvProp, m_pParentArrayPropName) == 0x58);
static_assert(sizeof(RecvProp) == 0x60);
static_assert(offsetof(RecvTable, m_pProps) == 0x00);
static_assert(offsetof(RecvTable, m_nProps) == 0x08);
static_assert(offsetof(RecvTable, m_pDecoder) == 0x10);
static_assert(offsetof(RecvTable, m_pNetTableName) == 0x18);
static_assert(offsetof(RecvTable, m_bInitialized) == 0x20);
static_assert(sizeof(RecvTable) == 0x28);
static_assert(offsetof(ClientClass, m_pNetworkName) == 0x10);
static_assert(offsetof(ClientClass, m_pRecvTable) == 0x18);
static_assert(offsetof(ClientClass, m_pNext) == 0x20);
static_assert(offsetof(ClientClass, m_ClassID) == 0x28);
static_assert(sizeof(ClientClass) == 0x30);
#endif

class IBaseClientDLL {
public:
	ClientClass* get_client_classes() {
#ifdef _WIN64
		// GetAllClasses returns a native process pointer in RAX on this build.
		using original_fn = ClientClass* (__fastcall*)(IBaseClientDLL*);
		const auto vtable = *reinterpret_cast<uintptr_t**>(this);
		if (!vtable || !vtable[Indices::get_client_classes])
			return nullptr;
		return reinterpret_cast<original_fn>(vtable[Indices::get_client_classes])(this);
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