#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <stdexcept>
#include <string>
#include <vector>
#include <atomic>
#include "vendor/minhook/include/MinHook.h"

struct Shared {
    uint32_t magic,version;
    volatile LONG seq,enabled;
    LONG x,y,width,height,buttons,wheelDelta,wheelSeq;
    volatile DWORD heartbeat,ownerPid,gamePid;
    volatile LONG status,backend,frameSeen,positionReads,buttonReads,focusWrites;
    char error[256],module[128];
};
static_assert(sizeof(Shared)==464,"IPC layout");
struct Command {int x,y,width,height,buttons,wheelDelta,wheelSeq;};
struct V2 {float x,y;};
struct V3 {float x,y,z;};
#pragma pack(push,1)
struct MouseEvent {
    uint32_t type; uint16_t size,device;
    double time; int32_t eventId; uint32_t format;
    V2 position,delta,scroll;
    uint16_t buttons,displayIndex,clickCount;
    uint8_t padding[2];
};
#pragma pack(pop)
static_assert(sizeof(MouseEvent)==56,"event allocation includes alignment padding");
static_assert(offsetof(MouseEvent,position)==24,"StateEvent payload offset");

struct Api {
    void* (*domain_get)(); void* (*thread_attach)(void*); void (*thread_detach)(void*);
    const void** (*domain_get_assemblies)(void*,size_t*);
    void* (*assembly_get_image)(const void*); const char* (*image_get_name)(void*);
    void* (*class_from_name)(void*,const char*,const char*);
    void* (*class_from_type)(void*); int32_t (*class_value_size)(void*,uint32_t*);
    const char* (*class_get_name)(void*); void* (*object_get_class)(void*);
    void* (*class_get_method_from_name)(void*,const char*,int);
    void* (*class_get_methods)(void*,void**); const char* (*method_get_name)(void*);
    uint32_t (*method_get_param_count)(void*); void* (*method_get_param)(void*,uint32_t);
    char* (*type_get_name)(void*); void (*free)(void*);
    void* (*runtime_invoke)(void*,void*,void**,void**); void* (*object_unbox)(void*);
    void* (*string_new)(const char*);
    uintptr_t (*gchandle_new)(void*,bool); void (*gchandle_free)(uintptr_t);
    void* (*gchandle_get_target)(uintptr_t);
    void* (*class_get_field_from_name)(void*,const char*); size_t (*field_get_offset)(void*);
    void* (*resolve_icall)(const char*);
    void (*format_exception)(void*,char*,int);
    void Bind(HMODULE game) {
#define BIND(n) n=reinterpret_cast<decltype(n)>(GetProcAddress(game,"il2cpp_" #n)); if(!n) throw std::runtime_error("Missing il2cpp_" #n)
        BIND(domain_get);BIND(thread_attach);BIND(thread_detach);BIND(domain_get_assemblies);
        BIND(assembly_get_image);BIND(image_get_name);BIND(class_from_name);BIND(class_from_type);
        BIND(class_value_size);BIND(class_get_name);BIND(object_get_class);BIND(class_get_method_from_name);
        BIND(class_get_methods);BIND(method_get_name);BIND(method_get_param_count);BIND(method_get_param);
        BIND(type_get_name);BIND(free);BIND(runtime_invoke);BIND(object_unbox);BIND(string_new);
        BIND(gchandle_new);BIND(gchandle_free);BIND(gchandle_get_target);
        BIND(class_get_field_from_name);BIND(field_get_offset);BIND(resolve_icall);BIND(format_exception);
#undef BIND
    }
    void* Invoke(void* method,void* self=nullptr,void** args=nullptr) {
        if(!method) throw std::runtime_error("Missing managed method");
        void* exception=nullptr; void* result=runtime_invoke(method,self,args,&exception);
        if(exception) {char text[512]={};format_exception(exception,text,511);throw std::runtime_error(text);}
        return result;
    }
    void* Method(void* cls,const char* name,int count,const char* firstType=nullptr) {
        void* iter=nullptr;void* method;
        while((method=class_get_methods(cls,&iter))) {
            if(strcmp(method_get_name(method),name)||method_get_param_count(method)!=uint32_t(count)) continue;
            if(firstType && count) {
                char* t=type_get_name(method_get_param(method,0));bool match=!strcmp(t,firstType);free(t);
                if(!match) continue;
            }
            return method;
        }
        throw std::runtime_error(std::string("Missing method ")+class_get_name(cls)+"."+name);
    }
    bool Bool(void* method,void* self=nullptr) {
        void* v=Invoke(method,self);if(!v) throw std::runtime_error("Missing boolean result");
        return *static_cast<bool*>(object_unbox(v));
    }
    int Int(void* method,void* self=nullptr) {
        void* v=Invoke(method,self);if(!v) throw std::runtime_error("Missing integer result");
        return *static_cast<int*>(object_unbox(v));
    }
} api;

static Shared* shared;
static HANDLE mapping;
static HMODULE selfModule;
static volatile LONG inHooks;
static bool hooksInstalled;
static HWND gameWindow;
static std::atomic<bool> forcedClickThrough{false};
static std::atomic<LONG_PTR> requestedStyle{0};
static std::atomic<LONG_PTR> originalTransparent{0};
static thread_local bool changingStyle;
static LONG_PTR (WINAPI *originalSetPtrW)(HWND,int,LONG_PTR);
static LONG_PTR (WINAPI *originalSetPtrA)(HWND,int,LONG_PTR);
static LONG (WINAPI *originalSetLongW)(HWND,int,LONG);
static LONG (WINAPI *originalSetLongA)(HWND,int,LONG);
static int (*frameCount)();
static double (*inputTime)();
static void (*originalUpdate)(void*,void*);
static void (*originalPosition)(V3*);
static void (*originalScroll)(V2*);
static bool (*originalHeld)(int),(*originalDown)(int),(*originalUp)(int);
static void *registerLayout,*removeLayout,*addDevice,*removeDevice,*queueEvent;
static void *enableDevice,*disableDevice,*deviceEnabled,*deviceAdded,*deviceId,*deviceBackground;
static void *mouseCurrent,*setMouseCurrent,*keyboardCurrent,*currentModule,*ignoreFocus,*wheelScaleGetter;
static float wheelScale=120;
static std::atomic<bool> cleanupComplete{true};
static int matcherSize;
static size_t focusOffset;
static uintptr_t virtualHandle,mouseHandle,keyboardHandle;
static_assert(sizeof(virtualHandle)==sizeof(void*),"Unity 6 GC handles are pointer-sized");
static bool mouseDisabled,keyboardDisabled,layoutRegistered;
static int lastFrame=-1,previousButtons,downButtons,upButtons,lastWheelSequence;
static Command command={};
static V2 previousPosition={};
static bool havePosition;

struct HookCall {HookCall(){InterlockedIncrement(&inHooks);}~HookCall(){InterlockedDecrement(&inHooks);}};
static void Fail(const std::string& text) {
    if(!shared) return;
    strncpy(shared->error,text.c_str(),sizeof(shared->error)-1);shared->error[255]=0;
    MemoryBarrier();InterlockedExchange(&shared->status,-3);
}
static bool Lease() {
    return shared && shared->magic==0x54424832 && shared->version==1 &&
        shared->gamePid==GetCurrentProcessId() && shared->status==2 && shared->enabled==1 &&
        DWORD(GetTickCount()-shared->heartbeat)<3000;
}
static LONG_PTR FilterStyle(HWND window,int index,LONG_PTR value) {
    if(!changingStyle && window==gameWindow && index==GWL_EXSTYLE && (Lease()||forcedClickThrough.load())) {
        if(!forcedClickThrough.exchange(true)) originalTransparent.store(GetWindowLongPtrW(window,GWL_EXSTYLE)&WS_EX_TRANSPARENT);
        requestedStyle.store(value);
        return value|WS_EX_TRANSPARENT;
    }
    return value;
}
static LONG_PTR WINAPI SetPtrW(HWND w,int i,LONG_PTR value) {HookCall call;value=FilterStyle(w,i,value);bool previous=changingStyle;changingStyle=true;LONG_PTR result=originalSetPtrW(w,i,value);changingStyle=previous;return result;}
static LONG_PTR WINAPI SetPtrA(HWND w,int i,LONG_PTR value) {HookCall call;value=FilterStyle(w,i,value);bool previous=changingStyle;changingStyle=true;LONG_PTR result=originalSetPtrA(w,i,value);changingStyle=previous;return result;}
static LONG WINAPI SetLongW(HWND w,int i,LONG value) {HookCall call;value=LONG(FilterStyle(w,i,value));bool previous=changingStyle;changingStyle=true;LONG result=originalSetLongW(w,i,value);changingStyle=previous;return result;}
static LONG WINAPI SetLongA(HWND w,int i,LONG value) {HookCall call;value=LONG(FilterStyle(w,i,value));bool previous=changingStyle;changingStyle=true;LONG result=originalSetLongA(w,i,value);changingStyle=previous;return result;}
static void SetClickThrough(bool enabled) {
    if(!gameWindow || !IsWindow(gameWindow)) return;
    if(enabled) {
        if(!forcedClickThrough.exchange(true)) {
            LONG_PTR original=GetWindowLongPtrW(gameWindow,GWL_EXSTYLE);
            requestedStyle.store(original);originalTransparent.store(original&WS_EX_TRANSPARENT);
        }
    } else if(!forcedClickThrough.exchange(false)) return;
    LONG_PTR value=(requestedStyle.load()&~LONG_PTR(WS_EX_TRANSPARENT))|(enabled?WS_EX_TRANSPARENT:originalTransparent.load());
    bool previous=changingStyle;changingStyle=true;
    originalSetPtrW(gameWindow,GWL_EXSTYLE,value);
    changingStyle=previous;
}
static bool ReadCommand(Command& value) {
    for(int tries=0;tries<6;tries++) {
        LONG before=shared->seq;if(before&1) continue;MemoryBarrier();
        value={shared->x,shared->y,shared->width,shared->height,shared->buttons,shared->wheelDelta,shared->wheelSeq};
        MemoryBarrier();if(before==shared->seq) {
            return value.width>0 && value.height>0 && value.width<=16384 && value.height<=16384 &&
                value.x>=0 && value.x<value.width && value.y>=0 && value.y<value.height && (value.buttons&~7)==0;
        }
    }
    return false;
}
static bool Refresh() {
    if(!Lease()) return false;
    int frame=frameCount();
    if(frame!=lastFrame) {
        Command next;
        if(!ReadCommand(next)) return false;
        lastFrame=frame;downButtons=next.buttons&~previousButtons;upButtons=previousButtons&~next.buttons;
        previousButtons=next.buttons;
        if(next.wheelSeq==lastWheelSequence) next.wheelDelta=0;
        else lastWheelSequence=next.wheelSeq;
        command=next; shared->frameSeen=frame;
    }
    return true;
}
static void Position(V3* out) {
    HookCall call;
    if(Refresh()) {*out={float(command.x),float(command.height-1-command.y),0};InterlockedIncrement(&shared->positionReads);}
    else originalPosition(out);
}
static void Scroll(V2* out) {
    HookCall call;
    if(Refresh()) *out={0,float(command.wheelDelta)}; else originalScroll(out);
}
static bool Held(int button) {HookCall call;if(Refresh() && button>=0 && button<3) return (command.buttons&(1<<button))!=0;return originalHeld(button);}
static bool Down(int button) {HookCall call;if(Refresh() && button>=0 && button<3) return (downButtons&(1<<button))!=0;return originalDown(button);}
static bool Up(int button) {HookCall call;if(Refresh() && button>=0 && button<3) return (upButtons&(1<<button))!=0;return originalUp(button);}

static void ReleaseHandle(uintptr_t& handle) {if(handle){api.gchandle_free(handle);handle=0;}}
static void DisablePhysical(uintptr_t handle,bool& disabled) {
    if(!handle||disabled) return;
    void* device=api.gchandle_get_target(handle);
    if(device && api.Bool(deviceAdded,device) && api.Bool(deviceEnabled,device)) {
        bool keep=false;void* args[]={device,&keep};api.Invoke(disableDevice,nullptr,args);disabled=true;
    }
}
static void RestorePhysical(uintptr_t& handle,bool& disabled) {
    if(handle) {
        void* device=api.gchandle_get_target(handle);
        if(device && disabled && api.Bool(deviceAdded,device)) {void* args[]={device};api.Invoke(enableDevice,nullptr,args);}
    }
    disabled=false;ReleaseHandle(handle);
}
static void Cleanup() {
    // Runs only from EventSystem.Update, on Unity's own main thread.
    if(virtualHandle) {
        void* device=api.gchandle_get_target(virtualHandle);
        if(device && api.Bool(deviceAdded,device)) {void* args[]={device};api.Invoke(removeDevice,nullptr,args);}
        ReleaseHandle(virtualHandle);
    }
    if(mouseHandle) {
        void* mouse=api.gchandle_get_target(mouseHandle);
        if(mouse && api.Bool(deviceAdded,mouse)) {void* args[]={mouse};api.Invoke(setMouseCurrent,nullptr,args);}
    }
    RestorePhysical(mouseHandle,mouseDisabled);RestorePhysical(keyboardHandle,keyboardDisabled);
    if(layoutRegistered) {void* args[]={api.string_new("TaskbarHeroVirtualMouse")};api.Invoke(removeLayout,nullptr,args);layoutRegistered=false;}
    previousButtons=downButtons=upButtons=0;lastFrame=-1;lastWheelSequence=0;havePosition=false;
    SetClickThrough(false);
    cleanupComplete.store(true,std::memory_order_release);
}
static void PrepareDevice() {
    if(virtualHandle) return;
    cleanupComplete.store(false,std::memory_order_release);
    if(wheelScaleGetter) {
        void* value=api.Invoke(wheelScaleGetter);
        if(value) {float actual=*static_cast<float*>(api.object_unbox(value));if(actual>0 && actual<=1000) wheelScale=actual;}
    }
    void* mouse=api.Invoke(mouseCurrent);if(mouse) mouseHandle=api.gchandle_new(mouse,false);
    void* keyboard=api.Invoke(keyboardCurrent);if(keyboard) keyboardHandle=api.gchandle_new(keyboard,false);
    std::vector<uint8_t> matcher(matcherSize,0);
    void* registration[]={api.string_new("{\"name\":\"TaskbarHeroVirtualMouse\",\"extend\":\"Mouse\",\"runInBackground\":\"enabled\"}"),api.string_new("TaskbarHeroVirtualMouse"),matcher.data()};
    api.Invoke(registerLayout,nullptr,registration);layoutRegistered=true;
    void* args[]={api.string_new("TaskbarHeroVirtualMouse"),api.string_new("TaskbarHeroAssistant"),nullptr};
    void* device=api.Invoke(addDevice,nullptr,args);
    if(!device) throw std::runtime_error("Virtual mouse was not created");
    virtualHandle=api.gchandle_new(device,false);
    if(!api.Bool(deviceBackground,device)) throw std::runtime_error("Virtual mouse cannot run in background");
    if(!api.Bool(deviceEnabled,device)) {void* enable[]={device};api.Invoke(enableDevice,nullptr,enable);}
    DisablePhysical(mouseHandle,mouseDisabled);DisablePhysical(keyboardHandle,keyboardDisabled);
}
static void SendState() {
    if(!Refresh()) return;
    void* device=api.gchandle_get_target(virtualHandle);
    int id=api.Int(deviceId,device);
    if(id<=0||id>65535) throw std::runtime_error("Virtual mouse device ID out of range");
    MouseEvent event={};
    event.type=0x53544154;event.size=54;event.device=uint16_t(id);event.time=inputTime();event.format=0x4d4f5553;
    event.position={float(command.x),float(command.height-1-command.y)};
    event.delta=havePosition?V2{event.position.x-previousPosition.x,event.position.y-previousPosition.y}:V2{0,0};
    event.scroll={0,float(command.wheelDelta)*wheelScale};event.buttons=uint16_t(command.buttons);
    void* pointer=&event;void* args[]={&pointer};api.Invoke(queueEvent,nullptr,args);
    previousPosition=event.position;havePosition=true;
    InterlockedIncrement(&shared->positionReads);
    if(downButtons||upButtons) InterlockedIncrement(&shared->buttonReads);
}
static void Update(void* system,void* method) {
    HookCall call;
    bool changedFocus=false,oldFocus=false;
    try {
        if(Lease()) {
            SetClickThrough(true);
            PrepareDevice();
            DisablePhysical(mouseHandle,mouseDisabled);DisablePhysical(keyboardHandle,keyboardDisabled);
            SendState();
            void* module=api.Invoke(currentModule,system);
            if(module && !api.Bool(ignoreFocus,module)) {
                memcpy(&oldFocus,static_cast<char*>(system)+focusOffset,1);
                if(!oldFocus) {bool yes=true;memcpy(static_cast<char*>(system)+focusOffset,&yes,1);changedFocus=true;InterlockedIncrement(&shared->focusWrites);}
            }
        } else if(virtualHandle || layoutRegistered || mouseHandle || keyboardHandle || forcedClickThrough.load()) Cleanup();
    } catch(const std::exception& e) {
        Fail(e.what());
        try {Cleanup();} catch(...) { }
    }
    originalUpdate(system,method);
    if(changedFocus) memcpy(static_cast<char*>(system)+focusOffset,&oldFocus,1);
}

static void* Image(void* domain,const char* wanted) {
    size_t count=0;const void** assemblies=api.domain_get_assemblies(domain,&count);
    for(size_t i=0;i<count;i++) {void* image=api.assembly_get_image(assemblies[i]);if(!strcmp(api.image_get_name(image),wanted)) return image;}
    throw std::runtime_error(std::string("Missing image ")+wanted);
}
static void* Class(void* image,const char* ns,const char* name) {
    void* cls=api.class_from_name(image,ns,name);if(!cls) throw std::runtime_error(std::string("Missing class ")+name);return cls;
}
static void Hook(void* target,void* detour,void** original) {
    if(!target) throw std::runtime_error("Input hook target was not resolved");
    MEMORY_BASIC_INFORMATION mem={};if(!VirtualQuery(target,&mem,sizeof(mem)) || !(mem.Protect&(PAGE_EXECUTE|PAGE_EXECUTE_READ|PAGE_EXECUTE_READWRITE|PAGE_EXECUTE_WRITECOPY))) throw std::runtime_error("Input hook target is not executable");
    MH_STATUS result=MH_CreateHook(target,detour,original);
    if(result!=MH_OK) throw std::runtime_error(std::string("Create input hook: ")+MH_StatusToString(result));
}
static void Initialize() {
    HMODULE game=GetModuleHandleW(L"GameAssembly.dll");if(!game) throw std::runtime_error("GameAssembly not loaded");
    api.Bind(game);void* domain=api.domain_get();void* thread=api.thread_attach(domain);
    try {
        EnumWindows([](HWND window,LPARAM)->BOOL {
            DWORD pid=0;GetWindowThreadProcessId(window,&pid);
            if(pid!=GetCurrentProcessId()||GetWindow(window,GW_OWNER)!=nullptr) return TRUE;
            wchar_t title[64]={};GetWindowTextW(window,title,64);
            if(_wcsicmp(title,L"TaskBarHero")) return TRUE;
            gameWindow=window;return FALSE;
        },0);
        if(!gameWindow) throw std::runtime_error("TaskBarHero window was not found");
        void* input=Image(domain,"Unity.InputSystem.dll"),*ui=Image(domain,"UnityEngine.UI.dll");
        void* systemClass=Class(ui,"UnityEngine.EventSystems","EventSystem");
        void* inputClass=Class(input,"UnityEngine.InputSystem","InputSystem");
        void* deviceClass=Class(input,"UnityEngine.InputSystem","InputDevice");
        void* mouseClass=Class(input,"UnityEngine.InputSystem","Mouse");
        void* keyboardClass=Class(input,"UnityEngine.InputSystem","Keyboard");
        void* moduleClass=Class(input,"UnityEngine.InputSystem.UI","InputSystemUIInputModule");
        currentModule=api.Method(systemClass,"get_currentInputModule",0);
        ignoreFocus=api.Method(moduleClass,"get_shouldIgnoreFocus",0);
        registerLayout=api.Method(inputClass,"RegisterLayout",3,"System.String");
        removeLayout=api.Method(inputClass,"RemoveLayout",1,"System.String");
        addDevice=api.Method(inputClass,"AddDevice",3,"System.String");
        removeDevice=api.Method(inputClass,"RemoveDevice",1,"UnityEngine.InputSystem.InputDevice");
        queueEvent=api.Method(inputClass,"QueueEvent",1,"UnityEngine.InputSystem.LowLevel.InputEventPtr");
        enableDevice=api.Method(inputClass,"EnableDevice",1,"UnityEngine.InputSystem.InputDevice");
        disableDevice=api.Method(inputClass,"DisableDevice",2,"UnityEngine.InputSystem.InputDevice");
        deviceEnabled=api.Method(deviceClass,"get_enabled",0);deviceAdded=api.Method(deviceClass,"get_added",0);
        deviceId=api.Method(deviceClass,"get_deviceId",0);deviceBackground=api.Method(deviceClass,"get_canRunInBackground",0);
        mouseCurrent=api.Method(mouseClass,"get_current",0);keyboardCurrent=api.Method(keyboardClass,"get_current",0);
        setMouseCurrent=api.Method(mouseClass,"set_current",1,"UnityEngine.InputSystem.Mouse");
        try {wheelScaleGetter=api.Method(inputClass,"get_scrollWheelDeltaPerTick",0);} catch(const std::exception&) {wheelScaleGetter=nullptr;}
        uint32_t alignment=0;
        matcherSize=api.class_value_size(api.class_from_type(api.method_get_param(registerLayout,2)),&alignment);
        if(matcherSize<1||matcherSize>256) throw std::runtime_error("Unexpected nullable matcher layout");
        void* mouseState=Class(input,"UnityEngine.InputSystem.LowLevel","MouseState");
        int stateSize=api.class_value_size(mouseState,&alignment);
        if(stateSize!=30 && stateSize!=32) throw std::runtime_error("Unsupported MouseState layout");
        void* focus=api.class_get_field_from_name(systemClass,"m_HasFocus");if(!focus) throw std::runtime_error("EventSystem focus field missing");
        focusOffset=api.field_get_offset(focus);if(focusOffset<16||focusOffset>1024) throw std::runtime_error("Invalid EventSystem layout");
        frameCount=reinterpret_cast<decltype(frameCount)>(api.resolve_icall("UnityEngine.Time::get_frameCount()"));
        inputTime=reinterpret_cast<decltype(inputTime)>(api.resolve_icall("UnityEngineInternal.Input.NativeInputSystem::get_currentTime()"));
        if(!frameCount||!inputTime) throw std::runtime_error("Game clock was not resolved");
        MH_STATUS init=MH_Initialize();if(init!=MH_OK) throw std::runtime_error("MinHook initialization failed");
        Hook(*reinterpret_cast<void**>(api.Method(systemClass,"Update",0)),reinterpret_cast<void*>(Update),reinterpret_cast<void**>(&originalUpdate));
        Hook(api.resolve_icall("UnityEngine.Input::get_mousePosition_Injected(UnityEngine.Vector3&)"),reinterpret_cast<void*>(Position),reinterpret_cast<void**>(&originalPosition));
        Hook(api.resolve_icall("UnityEngine.Input::get_mouseScrollDelta_Injected(UnityEngine.Vector2&)"),reinterpret_cast<void*>(Scroll),reinterpret_cast<void**>(&originalScroll));
        Hook(api.resolve_icall("UnityEngine.Input::GetMouseButton(System.Int32)"),reinterpret_cast<void*>(Held),reinterpret_cast<void**>(&originalHeld));
        Hook(api.resolve_icall("UnityEngine.Input::GetMouseButtonDown(System.Int32)"),reinterpret_cast<void*>(Down),reinterpret_cast<void**>(&originalDown));
        Hook(api.resolve_icall("UnityEngine.Input::GetMouseButtonUp(System.Int32)"),reinterpret_cast<void*>(Up),reinterpret_cast<void**>(&originalUp));
        HMODULE user=GetModuleHandleW(L"user32.dll");
        Hook(reinterpret_cast<void*>(GetProcAddress(user,"SetWindowLongPtrW")),reinterpret_cast<void*>(SetPtrW),reinterpret_cast<void**>(&originalSetPtrW));
        Hook(reinterpret_cast<void*>(GetProcAddress(user,"SetWindowLongPtrA")),reinterpret_cast<void*>(SetPtrA),reinterpret_cast<void**>(&originalSetPtrA));
        Hook(reinterpret_cast<void*>(GetProcAddress(user,"SetWindowLongW")),reinterpret_cast<void*>(SetLongW),reinterpret_cast<void**>(&originalSetLongW));
        Hook(reinterpret_cast<void*>(GetProcAddress(user,"SetWindowLongA")),reinterpret_cast<void*>(SetLongA),reinterpret_cast<void**>(&originalSetLongA));
        if(MH_EnableHook(MH_ALL_HOOKS)!=MH_OK) throw std::runtime_error("Cannot enable game input component");
        hooksInstalled=true;shared->backend=2;strcpy(shared->module,"InputSystemUIInputModule / TaskbarHeroVirtualMouse");
        shared->error[0]=0;MemoryBarrier();InterlockedExchange(&shared->status,2);
    } catch(...) {api.thread_detach(thread);throw;}
    api.thread_detach(thread);
}
static DWORD WINAPI Worker(void*) {
    wchar_t name[128];swprintf(name,128,L"Local\\TaskbarHeroInput_v1_%lu",GetCurrentProcessId());
    mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(Shared),name);
    if(!mapping) return 1;
    shared=static_cast<Shared*>(MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,sizeof(Shared)));
    if(!shared) {CloseHandle(mapping);return 2;}
    // The library may finish loading after the caller cancelled. Wait for a
    // legitimate reconnect instead of leaving a loaded but permanently dead DLL.
    while(shared->magic!=0x54424832 || shared->version!=1 || shared->gamePid!=GetCurrentProcessId()) Sleep(100);
    try {Initialize();} catch(const std::exception& e) {Fail(e.what());MH_DisableHook(MH_ALL_HOOKS);MH_Uninitialize();}
    for(;;) {
        if(shared->enabled==-1 && cleanupComplete.load(std::memory_order_acquire)) {
            if(hooksInstalled) MH_DisableHook(MH_ALL_HOOKS);
            while(InterlockedCompareExchange(&inHooks,0,0)!=0) Sleep(20);
            Sleep(100);MH_Uninitialize();InterlockedExchange(&shared->status,9);
            UnmapViewOfFile(shared);shared=nullptr;CloseHandle(mapping);
            FreeLibraryAndExitThread(selfModule,0);
        }
        Sleep(50);
    }
}
BOOL WINAPI DllMain(HINSTANCE module,DWORD reason,LPVOID) {
    if(reason==DLL_PROCESS_ATTACH) {
        selfModule=module;DisableThreadLibraryCalls(module);
        HANDLE thread=CreateThread(nullptr,0,Worker,nullptr,0,nullptr);if(thread) CloseHandle(thread);
    }
    return TRUE;
}
