#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <cstdio>
#include <cstdint>
#include <cwchar>
struct Header {uint32_t magic,version;volatile LONG seq;DWORD pid,width,height,stride,tick;volatile DWORD request;volatile LONG status;DWORD format;volatile LONG presents;BYTE reserved[80];};
static void PumpSleep(DWORD ms){DWORD start=GetTickCount();do{MSG m;while(PeekMessageW(&m,nullptr,0,0,PM_REMOVE)){TranslateMessage(&m);DispatchMessageW(&m);}Sleep(5);}while(GetTickCount()-start<ms);}
static int checks;
static void Check(bool ok,const char* label){if(!ok){std::fprintf(stderr,"FAIL %s\n",label);ExitProcess(1);}++checks;std::printf("PASS %s\n",label);}
struct Surface {
 HWND window;IDXGISwapChain* chain=nullptr;ID3D11Device* device=nullptr;ID3D11DeviceContext* context=nullptr;ID3D11RenderTargetView* view=nullptr;
 Surface(const wchar_t* title){
  window=CreateWindowExW(0,L"STATIC",title,WS_POPUP,0,0,64,48,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
  DXGI_SWAP_CHAIN_DESC d={};d.BufferDesc.Width=64;d.BufferDesc.Height=48;d.BufferDesc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;d.SampleDesc.Count=1;d.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;d.BufferCount=1;d.OutputWindow=window;d.Windowed=TRUE;d.SwapEffect=DXGI_SWAP_EFFECT_DISCARD;
  HRESULT hr=D3D11CreateDeviceAndSwapChain(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&d,&chain,&device,nullptr,&context);
  Check(SUCCEEDED(hr),"create isolated hidden D3D11 surface");
  ID3D11Texture2D* back=nullptr;chain->GetBuffer(0,__uuidof(ID3D11Texture2D),reinterpret_cast<void**>(&back));hr=device->CreateRenderTargetView(back,nullptr,&view);back->Release();Check(SUCCEEDED(hr),"create render target");
 }
 void Draw(float r,float g,float b){float c[]={r,g,b,1};context->ClearRenderTargetView(view,c);chain->Present(0,0);}
 ~Surface(){if(view)view->Release();if(context)context->Release();if(chain)chain->Release();if(device)device->Release();DestroyWindow(window);}
};
int wmain(int argc,wchar_t** argv){
 if(argc!=2)return 2;const wchar_t* dll=argv[1];
 Surface target(L"TaskBarHero"),other(L"Unrelated test surface");
 Check(LoadLibraryW(dll)!=nullptr,"load newly compiled bridge in this test process only");
 wchar_t name[128];swprintf(name,128,L"Local\\TaskbarHeroFrame_v1_%lu",GetCurrentProcessId());
 HANDLE mapping=nullptr;DWORD start=GetTickCount();
 while(!mapping&&GetTickCount()-start<5000){mapping=OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,name);PumpSleep(10);}
 Check(mapping!=nullptr,"native shared memory becomes available");
 auto h=static_cast<Header*>(MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,0));Check(h&&h->magic==0x54424631&&h->version==1&&h->pid==GetCurrentProcessId(),"protocol identity matches consumer");
 start=GetTickCount();while(!h->seq&&GetTickCount()-start<5000){h->request=GetTickCount();target.Draw(0.1f,0.2f,0.8f);PumpSleep(60);}
 Check(h->seq>0&&!(h->seq&1)&&h->status==1&&h->width==64&&h->height==48&&h->stride==256,"hidden surface produces complete frame");
 auto pixels=reinterpret_cast<BYTE*>(h)+128;
 Check(pixels[0]>=203&&pixels[0]<=205&&pixels[1]>=50&&pixels[1]<=52&&pixels[2]>=25&&pixels[2]<=27&&pixels[3]==255,"RGBA converted to opaque BGRA");
 LONG first=h->seq;PumpSleep(65);h->request=GetTickCount();target.Draw(0.8f,0.1f,0.2f);
 Check(h->seq!=first&&pixels[2]>=203&&pixels[2]<=205,"next request obtains changed pixels");
 first=h->seq;PumpSleep(65);other.Draw(1,1,1);Check(first==h->seq,"unrelated window cannot replace game frame");
 h->request=GetTickCount()-6000;PumpSleep(65);target.Draw(1,1,1);Check(first==h->seq,"capture stops without consumer heartbeat");
 UnmapViewOfFile(h);CloseHandle(mapping);std::printf("PASS %d native frame checks; no game process accessed\n",checks);return 0;
}
