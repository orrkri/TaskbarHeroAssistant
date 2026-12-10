#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <cstdint>
#include <cstring>
#include <cwchar>
#include <atomic>
#include "vendor/minhook/include/MinHook.h"

// Separate from the input protocol: only the game backbuffer is exported.
struct Header {uint32_t magic,version;volatile LONG seq;DWORD pid,width,height,stride,tick;volatile DWORD request;volatile LONG status;DWORD format;volatile LONG presents;BYTE reserved[80];};
static_assert(sizeof(Header)==128,"frame header");
constexpr DWORD capacity=2048*2048*4;
static Header* data;
static HWND target;
static HRESULT (STDMETHODCALLTYPE *presentOriginal)(IDXGISwapChain*,UINT,UINT);
static HRESULT (STDMETHODCALLTYPE *present1Original)(IDXGISwapChain1*,UINT,UINT,const DXGI_PRESENT_PARAMETERS*);
static std::atomic_flag copying=ATOMIC_FLAG_INIT;
static DWORD lastCopy;
template<class T>struct Com {T* p=nullptr;~Com(){if(p)p->Release();}T** out(){return &p;}T* operator->(){return p;}};
static bool Wanted(IDXGISwapChain* chain){DXGI_SWAP_CHAIN_DESC d={};return data && DWORD(GetTickCount()-data->request)<5000 && SUCCEEDED(chain->GetDesc(&d)) && d.OutputWindow==target;}
static void Capture(IDXGISwapChain* chain){
 if(!Wanted(chain))return;
 InterlockedIncrement(&data->presents);
 if(DWORD(GetTickCount()-lastCopy)<50 || copying.test_and_set())return;
 struct Release {~Release(){copying.clear();}} release;
 lastCopy=GetTickCount();
 Com<ID3D11Texture2D> source,staging,resolved;Com<ID3D11Device> device;Com<ID3D11DeviceContext> context;
 HRESULT hr=chain->GetBuffer(0,__uuidof(ID3D11Texture2D),reinterpret_cast<void**>(source.out()));
 if(FAILED(hr)){data->status=hr;return;}
 D3D11_TEXTURE2D_DESC d;source->GetDesc(&d);
 bool rgba=d.Format==DXGI_FORMAT_R8G8B8A8_UNORM||d.Format==DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
 bool bgra=d.Format==DXGI_FORMAT_B8G8R8A8_UNORM||d.Format==DXGI_FORMAT_B8G8R8A8_UNORM_SRGB;
 if(!d.Width||!d.Height||uint64_t(d.Width)*d.Height*4>capacity||(!rgba&&!bgra)){data->status=E_INVALIDARG;return;}
 source->GetDevice(device.out());device->GetImmediateContext(context.out());
 ID3D11Texture2D* readable=source.p;
 if(d.SampleDesc.Count>1){auto r=d;r.SampleDesc={1,0};r.BindFlags=0;r.MiscFlags=0;
  hr=device->CreateTexture2D(&r,nullptr,resolved.out());if(FAILED(hr)){data->status=hr;return;}
  context->ResolveSubresource(resolved.p,0,source.p,0,d.Format);readable=resolved.p;
 }
 auto s=d;s.SampleDesc={1,0};s.Usage=D3D11_USAGE_STAGING;s.BindFlags=0;s.CPUAccessFlags=D3D11_CPU_ACCESS_READ;s.MiscFlags=0;
 hr=device->CreateTexture2D(&s,nullptr,staging.out());if(FAILED(hr)){data->status=hr;return;}
 context->CopyResource(staging.p,readable);D3D11_MAPPED_SUBRESOURCE mapped={};
 hr=context->Map(staging.p,0,D3D11_MAP_READ,0,&mapped);if(FAILED(hr)){data->status=hr;return;}
 InterlockedIncrement(&data->seq);MemoryBarrier();
 BYTE* output=reinterpret_cast<BYTE*>(data)+sizeof(Header);
 for(UINT y=0;y<d.Height;y++){const BYTE* input=static_cast<BYTE*>(mapped.pData)+y*mapped.RowPitch;BYTE* row=output+y*d.Width*4;
  if(bgra)memcpy(row,input,d.Width*4);else for(UINT x=0;x<d.Width;x++){row[x*4]=input[x*4+2];row[x*4+1]=input[x*4+1];row[x*4+2]=input[x*4];row[x*4+3]=input[x*4+3];}
  for(UINT x=0;x<d.Width;x++)row[x*4+3]=255;
 }
 context->Unmap(staging.p,0);data->width=d.Width;data->height=d.Height;data->stride=d.Width*4;data->format=d.Format;data->tick=GetTickCount();data->status=1;
 MemoryBarrier();InterlockedIncrement(&data->seq);
}
static HRESULT STDMETHODCALLTYPE Present(IDXGISwapChain* c,UINT sync,UINT flags){Capture(c);HRESULT hr=presentOriginal(c,sync,flags);return hr==DXGI_STATUS_OCCLUDED&&Wanted(c)?S_OK:hr;}
static HRESULT STDMETHODCALLTYPE Present1(IDXGISwapChain1* c,UINT sync,UINT flags,const DXGI_PRESENT_PARAMETERS* p){Capture(c);HRESULT hr=present1Original(c,sync,flags,p);return hr==DXGI_STATUS_OCCLUDED&&Wanted(c)?S_OK:hr;}
static DWORD WINAPI Start(void*){
 EnumWindows([](HWND w,LPARAM)->BOOL {DWORD pid;GetWindowThreadProcessId(w,&pid);wchar_t title[64]={};GetWindowTextW(w,title,64);if(pid==GetCurrentProcessId()&&!wcscmp(title,L"TaskBarHero")){target=w;return FALSE;}return TRUE;},0);
 if(!target)return 1;
 wchar_t name[128];swprintf(name,128,L"Local\\TaskbarHeroFrame_v1_%lu",GetCurrentProcessId());
 HANDLE mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(Header)+capacity,name);if(!mapping)return 2;
 data=static_cast<Header*>(MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,0));if(!data){CloseHandle(mapping);return 3;}
 data->magic=0x54424631;data->version=1;data->pid=GetCurrentProcessId();data->status=0;
 HWND window=CreateWindowExW(0,L"STATIC",L"TBH frame initialization",WS_POPUP,0,0,16,16,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
 DXGI_SWAP_CHAIN_DESC d={};d.BufferDesc.Width=16;d.BufferDesc.Height=16;d.BufferDesc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;d.SampleDesc.Count=1;d.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;d.BufferCount=1;d.OutputWindow=window;d.Windowed=TRUE;d.SwapEffect=DXGI_SWAP_EFFECT_DISCARD;
 Com<IDXGISwapChain> chain;Com<ID3D11Device> device;Com<ID3D11DeviceContext> context;
 HRESULT hr=D3D11CreateDeviceAndSwapChain(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&d,chain.out(),device.out(),nullptr,context.out());
 if(FAILED(hr)){data->status=hr;DestroyWindow(window);return 4;}
 if(MH_Initialize()!=MH_OK){data->status=E_FAIL;DestroyWindow(window);return 5;}
 void** vt=*reinterpret_cast<void***>(chain.p);
 if(MH_CreateHook(vt[8],reinterpret_cast<void*>(Present),reinterpret_cast<void**>(&presentOriginal))!=MH_OK){data->status=E_FAIL;DestroyWindow(window);return 6;}
 Com<IDXGISwapChain1> chain1;if(SUCCEEDED(chain->QueryInterface(__uuidof(IDXGISwapChain1),reinterpret_cast<void**>(chain1.out())))){
  void** v1=*reinterpret_cast<void***>(chain1.p);MH_CreateHook(v1[22],reinterpret_cast<void*>(Present1),reinterpret_cast<void**>(&present1Original));
 }
 if(MH_EnableHook(MH_ALL_HOOKS)!=MH_OK)data->status=E_FAIL;
 DestroyWindow(window);return 0;
}
BOOL WINAPI DllMain(HINSTANCE module,DWORD reason,LPVOID){if(reason==DLL_PROCESS_ATTACH){DisableThreadLibraryCalls(module);HANDLE thread=CreateThread(nullptr,0,Start,nullptr,0,nullptr);if(thread)CloseHandle(thread);}return TRUE;}
