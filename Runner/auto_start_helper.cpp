#include "pch.h"
#include "auto_start_helper.h"

#include <Windows.h>
#include <Lmcons.h>
#include <string>
#include <comdef.h>
#include <taskschd.h>

#pragma comment(lib, "Taskschd.lib")
#pragma comment(lib, "Ole32.lib")

#define ExitOnFailure(hrExpr, msg) \
    if (FAILED(hrExpr))            \
    {                              \
        OutputDebugStringA(msg);   \
        goto LExit;                \
    }

#define ExitWithLastError(hrExpr, msg)            \
    {                                             \
        DWORD util_err = ::GetLastError();        \
        hrExpr = HRESULT_FROM_WIN32(util_err);    \
        OutputDebugStringA(msg);                  \
        goto LExit;                               \
    }

#define ExitFunction() \
    {                  \
        goto LExit;    \
    }

const DWORD USERNAME_DOMAIN_LEN = DNLEN + UNLEN + 2; // Domain Name + '\\' + User Name + '\0'
const DWORD USERNAME_LEN = UNLEN + 1; // User Name + '\0'

static bool internal_create_auto_start_task_for_this_user(bool runElevated)
{
    HRESULT hr = S_OK;

    WCHAR username_domain[USERNAME_DOMAIN_LEN];
    WCHAR username[USERNAME_LEN];

    std::wstring wstrTaskName;

    ITaskService* pService = NULL;
    ITaskFolder* pTaskFolder = NULL;
    ITaskDefinition* pTask = NULL;
    IRegistrationInfo* pRegInfo = NULL;
    ITaskSettings* pSettings = NULL;
    ITriggerCollection* pTriggerCollection = NULL;
    IRegisteredTask* pRegisteredTask = NULL;

    // Get Domain/Username for the trigger
    if (!GetEnvironmentVariableW(L"USERNAME", username, USERNAME_LEN))
    {
        ExitWithLastError(hr, "Getting username failed\n");
    }
    if (!GetEnvironmentVariableW(L"USERDOMAIN", username_domain, USERNAME_DOMAIN_LEN))
    {
        ExitWithLastError(hr, "Getting the user's domain failed\n");
    }
    wcscat_s(username_domain, USERNAME_DOMAIN_LEN, L"\\");
    wcscat_s(username_domain, USERNAME_DOMAIN_LEN, username);

    // Task Name
    wstrTaskName = L"Autorun for ";
    wstrTaskName += username;

    // Get executable path
    WCHAR wszExecutablePath[MAX_PATH];
    GetModuleFileNameW(NULL, wszExecutablePath, MAX_PATH);

    // Connect to Task Service
    hr = CoCreateInstance(CLSID_TaskScheduler,
        NULL,
        CLSCTX_INPROC_SERVER,
        IID_ITaskService,
        reinterpret_cast<void**>(&pService));
    ExitOnFailure(hr, "Failed to create an instance of ITaskService\n");

    hr = pService->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t());
    ExitOnFailure(hr, "ITaskService::Connect failed\n");

    // Get or create the Hutao task folder
    hr = pService->GetFolder(_bstr_t(L"\\Hutao"), &pTaskFolder);
    if (FAILED(hr))
    {
        ITaskFolder* pRootFolder = NULL;
        hr = pService->GetFolder(_bstr_t(L"\\"), &pRootFolder);
        ExitOnFailure(hr, "Cannot get Root Folder pointer\n");
        hr = pRootFolder->CreateFolder(_bstr_t(L"\\Hutao"), _variant_t(L""), &pTaskFolder);
        pRootFolder->Release();
        ExitOnFailure(hr, "Cannot create Hutao task folder\n");
    }

    // If task exists, enable it
    {
        IRegisteredTask* pExistingRegisteredTask = NULL;
        hr = pTaskFolder->GetTask(_bstr_t(wstrTaskName.c_str()), &pExistingRegisteredTask);
        if (SUCCEEDED(hr))
        {
            hr = pExistingRegisteredTask->put_Enabled(VARIANT_TRUE);
            pExistingRegisteredTask->Release();
            if (SUCCEEDED(hr))
            {
                ExitFunction();
            }
        }
    }

    // Create task definition
    hr = pService->NewTask(0, &pTask);
    ExitOnFailure(hr, "Failed to create a task definition\n");

    // Registration info
    hr = pTask->get_RegistrationInfo(&pRegInfo);
    ExitOnFailure(hr, "Cannot get identification pointer\n");
    hr = pRegInfo->put_Author(_bstr_t(username_domain));
    ExitOnFailure(hr, "Cannot put identification info\n");

    // Task settings
    hr = pTask->get_Settings(&pSettings);
    ExitOnFailure(hr, "Cannot get settings pointer\n");

    hr = pSettings->put_StartWhenAvailable(VARIANT_FALSE);
    ExitOnFailure(hr, "Cannot put_StartWhenAvailable setting info\n");
    hr = pSettings->put_StopIfGoingOnBatteries(VARIANT_FALSE);
    ExitOnFailure(hr, "Cannot put_StopIfGoingOnBatteries setting info\n");
    hr = pSettings->put_ExecutionTimeLimit(_bstr_t(L"PT0S")); //Unlimited
    ExitOnFailure(hr, "Cannot put_ExecutionTimeLimit setting info\n");
    hr = pSettings->put_DisallowStartIfOnBatteries(VARIANT_FALSE);
    ExitOnFailure(hr, "Cannot put_DisallowStartIfOnBatteries setting info\n");
    hr = pSettings->put_Priority(4);
    ExitOnFailure(hr, "Cannot put_Priority setting info\n");

    // Logon trigger
    hr = pTask->get_Triggers(&pTriggerCollection);
    ExitOnFailure(hr, "Cannot get trigger collection\n");

    // Add logon trigger
    {
        ITrigger* pTrigger = NULL;
        ILogonTrigger* pLogonTrigger = NULL;
        hr = pTriggerCollection->Create(TASK_TRIGGER_LOGON, &pTrigger);
        ExitOnFailure(hr, "Cannot create the trigger\n");

        hr = pTrigger->QueryInterface(
            IID_ILogonTrigger, reinterpret_cast<void**>(&pLogonTrigger));
        pTrigger->Release();
        ExitOnFailure(hr, "QueryInterface call failed for ILogonTrigger\n");

        hr = pLogonTrigger->put_Id(_bstr_t(L"Trigger1"));

        // Delay to ensure explorer is started
        hr = pLogonTrigger->put_Delay(_bstr_t(L"PT03S"));

        hr = pLogonTrigger->put_UserId(_bstr_t(username_domain));
        pLogonTrigger->Release();
        ExitOnFailure(hr, "Cannot add user ID to logon trigger\n");
    }

    // Exec action
    {
        IActionCollection* pActionCollection = NULL;
        IAction* pAction = NULL;
        IExecAction* pExecAction = NULL;
        hr = pTask->get_Actions(&pActionCollection);
        ExitOnFailure(hr, "Cannot get action collection\n");
        hr = pActionCollection->Create(TASK_ACTION_EXEC, &pAction);
        pActionCollection->Release();
        ExitOnFailure(hr, "Cannot create the action\n");

        // QI for exec action
        hr = pAction->QueryInterface(
            IID_IExecAction, reinterpret_cast<void**>(&pExecAction));
        pAction->Release();
        ExitOnFailure(hr, "QueryInterface call failed for IExecAction\n");

        // Set executable path
        hr = pExecAction->put_Path(_bstr_t(wszExecutablePath));
        pExecAction->Release();
        ExitOnFailure(hr, "Cannot set path of executable\n");
    }

    // Principal
    {
        IPrincipal* pPrincipal = NULL;
        hr = pTask->get_Principal(&pPrincipal);
        ExitOnFailure(hr, "Cannot get principal pointer\n");

        // Principal info
        hr = pPrincipal->put_Id(_bstr_t(L"Principal1"));

        hr = pPrincipal->put_UserId(_bstr_t(username_domain));

        hr = pPrincipal->put_LogonType(TASK_LOGON_INTERACTIVE_TOKEN);

        if (runElevated)
        {
            hr = pPrincipal->put_RunLevel(_TASK_RUNLEVEL::TASK_RUNLEVEL_HIGHEST);
        }
        else
        {
            hr = pPrincipal->put_RunLevel(_TASK_RUNLEVEL::TASK_RUNLEVEL_LUA);
        }
        pPrincipal->Release();
        ExitOnFailure(hr, "Cannot put principal run level\n");
    }
    // Register task
    {
        hr = pTaskFolder->RegisterTaskDefinition(
            _bstr_t(wstrTaskName.c_str()),
            pTask,
            TASK_CREATE_OR_UPDATE,
            _variant_t(username_domain),
            _variant_t(),
            TASK_LOGON_INTERACTIVE_TOKEN,
            _variant_t(),
            &pRegisteredTask);
        ExitOnFailure(hr, "Error saving the Task\n");
    }

LExit:
    if (pService)
        pService->Release();
    if (pTaskFolder)
        pTaskFolder->Release();
    if (pTask)
        pTask->Release();
    if (pRegInfo)
        pRegInfo->Release();
    if (pSettings)
        pSettings->Release();
    if (pTriggerCollection)
        pTriggerCollection->Release();
    if (pRegisteredTask)
        pRegisteredTask->Release();

    return (SUCCEEDED(hr));
}

static bool internal_delete_auto_start_task_for_this_user()
{
    HRESULT hr = S_OK;

    WCHAR username[USERNAME_LEN];
    std::wstring wstrTaskName;

    ITaskService* pService = NULL;
    ITaskFolder* pTaskFolder = NULL;

    // Get Username
    if (!GetEnvironmentVariableW(L"USERNAME", username, USERNAME_LEN))
    {
        ExitWithLastError(hr, "Getting username failed\n");
    }

    // Task Name
    wstrTaskName = L"Autorun for ";
    wstrTaskName += username;

    // Connect to Task Service
    hr = CoCreateInstance(CLSID_TaskScheduler,
        NULL,
        CLSCTX_INPROC_SERVER,
        IID_ITaskService,
        reinterpret_cast<void**>(&pService));
    ExitOnFailure(hr, "Failed to create an instance of ITaskService\n");

    hr = pService->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t());
    ExitOnFailure(hr, "ITaskService::Connect failed\n");

    // Get Hutao task folder
    hr = pService->GetFolder(_bstr_t(L"\\Hutao"), &pTaskFolder);
    if (FAILED(hr))
    {
        hr = S_OK;
        ExitFunction();
    }

    // Delete task if exists
    {
        IRegisteredTask* pExistingRegisteredTask = NULL;
        hr = pTaskFolder->GetTask(_bstr_t(wstrTaskName.c_str()), &pExistingRegisteredTask);
        if (SUCCEEDED(hr))
        {
            pExistingRegisteredTask->Release();
            hr = pTaskFolder->DeleteTask(_bstr_t(wstrTaskName.c_str()), 0);
        }
    }

LExit:
    if (pService)
        pService->Release();
    if (pTaskFolder)
        pTaskFolder->Release();

    return (SUCCEEDED(hr));
}

static bool internal_is_auto_start_task_active_for_this_user()
{
    HRESULT hr = S_OK;

    WCHAR username[USERNAME_LEN];
    std::wstring wstrTaskName;

    ITaskService* pService = NULL;
    ITaskFolder* pTaskFolder = NULL;

    // Get Username
    if (!GetEnvironmentVariableW(L"USERNAME", username, USERNAME_LEN))
    {
        ExitWithLastError(hr, "Getting username failed\n");
    }

    // Task Name
    wstrTaskName = L"Autorun for ";
    wstrTaskName += username;

    // Connect to Task Service
    hr = CoCreateInstance(CLSID_TaskScheduler,
        NULL,
        CLSCTX_INPROC_SERVER,
        IID_ITaskService,
        reinterpret_cast<void**>(&pService));
    ExitOnFailure(hr, "Failed to create an instance of ITaskService\n");

    hr = pService->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t());
    ExitOnFailure(hr, "ITaskService::Connect failed\n");

    // Get Hutao task folder
    hr = pService->GetFolder(_bstr_t(L"\\Hutao"), &pTaskFolder);
    ExitOnFailure(hr, "ITaskFolder doesn't exist\n");

    // Check task enabled state
    {
        IRegisteredTask* pExistingRegisteredTask = NULL;
        hr = pTaskFolder->GetTask(_bstr_t(wstrTaskName.c_str()), &pExistingRegisteredTask);
        if (SUCCEEDED(hr))
        {
            VARIANT_BOOL is_enabled;
            hr = pExistingRegisteredTask->get_Enabled(&is_enabled);
            pExistingRegisteredTask->Release();
            if (SUCCEEDED(hr))
            {
                hr = (is_enabled == VARIANT_TRUE) ? S_OK : E_FAIL;
                ExitFunction();
            }
        }
    }

LExit:
    if (pService)
        pService->Release();
    if (pTaskFolder)
        pTaskFolder->Release();

    return (SUCCEEDED(hr));
}

static bool internal_is_auto_start_task_run_elevated_for_this_user(bool* isRunElevated)
{
    if (!isRunElevated)
    {
        return false;
    }

    *isRunElevated = false;

    HRESULT hr = S_OK;

    WCHAR username[USERNAME_LEN];
    std::wstring wstrTaskName;

    ITaskService* pService = NULL;
    ITaskFolder* pTaskFolder = NULL;

    // Get Username
    if (!GetEnvironmentVariableW(L"USERNAME", username, USERNAME_LEN))
    {
        ExitWithLastError(hr, "Getting username failed\n");
    }

    // Task Name
    wstrTaskName = L"Autorun for ";
    wstrTaskName += username;

    // Connect to Task Service
    hr = CoCreateInstance(CLSID_TaskScheduler,
        NULL,
        CLSCTX_INPROC_SERVER,
        IID_ITaskService,
        reinterpret_cast<void**>(&pService));
    ExitOnFailure(hr, "Failed to create an instance of ITaskService\n");

    hr = pService->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t());
    ExitOnFailure(hr, "ITaskService::Connect failed\n");

    // Get Hutao task folder
    hr = pService->GetFolder(_bstr_t(L"\\Hutao"), &pTaskFolder);
    ExitOnFailure(hr, "ITaskFolder doesn't exist\n");

    // Read run level
    {
        IRegisteredTask* pExistingRegisteredTask = NULL;
        hr = pTaskFolder->GetTask(_bstr_t(wstrTaskName.c_str()), &pExistingRegisteredTask);
        if (SUCCEEDED(hr))
        {
            ITaskDefinition* pDef = NULL;
            hr = pExistingRegisteredTask->get_Definition(&pDef);
            if (SUCCEEDED(hr) && pDef)
            {
                IPrincipal* pPrincipal = NULL;
                hr = pDef->get_Principal(&pPrincipal);
                if (SUCCEEDED(hr) && pPrincipal)
                {
                    TASK_RUNLEVEL_TYPE runLevel;
                    hr = pPrincipal->get_RunLevel(&runLevel);
                    if (SUCCEEDED(hr))
                    {
                        *isRunElevated = (runLevel == TASK_RUNLEVEL_HIGHEST);
                    }
                    pPrincipal->Release();
                }
                pDef->Release();
            }
            pExistingRegisteredTask->Release();
            ExitFunction();
        }
    }

LExit:
    if (pService)
        pService->Release();
    if (pTaskFolder)
        pTaskFolder->Release();

    return (SUCCEEDED(hr));
}

static bool internal_get_auto_start_task_executable_path_for_this_user(WCHAR* buffer, DWORD cchBuffer)
{
    if (!buffer || cchBuffer == 0)
    {
        return false;
    }

    buffer[0] = L'\0';

    HRESULT hr = S_OK;

    WCHAR username[USERNAME_LEN];
    std::wstring wstrTaskName;

    ITaskService* pService = NULL;
    ITaskFolder* pTaskFolder = NULL;
    IRegisteredTask* pExistingRegisteredTask = NULL;
    ITaskDefinition* pDef = NULL;
    IActionCollection* pActions = NULL;
    IAction* pAction = NULL;
    IExecAction* pExecAction = NULL;
    BSTR bstrPath = NULL;

    if (!GetEnvironmentVariableW(L"USERNAME", username, USERNAME_LEN))
    {
        ExitWithLastError(hr, "Getting username failed\n");
    }

    wstrTaskName = L"Autorun for ";
    wstrTaskName += username;

    hr = CoCreateInstance(CLSID_TaskScheduler,
        NULL,
        CLSCTX_INPROC_SERVER,
        IID_ITaskService,
        reinterpret_cast<void**>(&pService));
    ExitOnFailure(hr, "Failed to create an instance of ITaskService\n");

    hr = pService->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t());
    ExitOnFailure(hr, "ITaskService::Connect failed\n");

    hr = pService->GetFolder(_bstr_t(L"\\Hutao"), &pTaskFolder);
    ExitOnFailure(hr, "ITaskFolder doesn't exist\n");

    hr = pTaskFolder->GetTask(_bstr_t(wstrTaskName.c_str()), &pExistingRegisteredTask);
    ExitOnFailure(hr, "GetTask failed\n");

    hr = pExistingRegisteredTask->get_Definition(&pDef);
    ExitOnFailure(hr, "get_Definition failed\n");

    hr = pDef->get_Actions(&pActions);
    ExitOnFailure(hr, "get_Actions failed\n");

    hr = pActions->get_Item(1, &pAction); // 1-based
    ExitOnFailure(hr, "get_Item(1) failed\n");

    hr = pAction->QueryInterface(IID_IExecAction, (void**)&pExecAction);
    ExitOnFailure(hr, "QueryInterface(IExecAction) failed\n");

    hr = pExecAction->get_Path(&bstrPath);
    ExitOnFailure(hr, "get_Path failed\n");

    if (bstrPath)
    {
        wcsncpy_s(buffer, cchBuffer, bstrPath, _TRUNCATE);
    }

LExit:
    if (bstrPath)
        SysFreeString(bstrPath);
    if (pExecAction)
        pExecAction->Release();
    if (pAction)
        pAction->Release();
    if (pActions)
        pActions->Release();
    if (pDef)
        pDef->Release();
    if (pExistingRegisteredTask)
        pExistingRegisteredTask->Release();
    if (pService)
        pService->Release();
    if (pTaskFolder)
        pTaskFolder->Release();

    return (SUCCEEDED(hr) && buffer[0] != L'\0');
}

extern "C" __declspec(dllexport) BOOL WINAPI create_auto_start_task_for_this_user(BOOL runElevated)
{
    try
    {
        // Ensure COM initialized on this thread
        HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
        bool result = false;
        if (SUCCEEDED(hr) || hr == RPC_E_CHANGED_MODE)
        {
            result = internal_create_auto_start_task_for_this_user(runElevated != FALSE);
            if (SUCCEEDED(hr))
            {
                CoUninitialize();
            }
        }
        return result ? TRUE : FALSE;
    }
    catch (...)
    {
        return FALSE;
    }
}

extern "C" __declspec(dllexport) BOOL WINAPI delete_auto_start_task_for_this_user()
{
    try
    {
        HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
        bool result = false;
        if (SUCCEEDED(hr) || hr == RPC_E_CHANGED_MODE)
        {
            result = internal_delete_auto_start_task_for_this_user();
            if (SUCCEEDED(hr))
            {
                CoUninitialize();
            }
        }
        return result ? TRUE : FALSE;
    }
    catch (...)
    {
        return FALSE;
    }
}

extern "C" __declspec(dllexport) BOOL WINAPI is_auto_start_task_active_for_this_user()
{
    try
    {
        HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
        bool result = false;
        if (SUCCEEDED(hr) || hr == RPC_E_CHANGED_MODE)
        {
            result = internal_is_auto_start_task_active_for_this_user();
            if (SUCCEEDED(hr))
            {
                CoUninitialize();
            }
        }
        return result ? TRUE : FALSE;
    }
    catch (...)
    {
        return FALSE;
    }
}

extern "C" __declspec(dllexport) BOOL WINAPI is_auto_start_task_run_elevated_for_this_user()
{
    try
    {
        HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
        bool result = false;
        bool isRunElevated = false;
        if (SUCCEEDED(hr) || hr == RPC_E_CHANGED_MODE)
        {
            result = internal_is_auto_start_task_run_elevated_for_this_user(&isRunElevated);
            if (SUCCEEDED(hr))
            {
                CoUninitialize();
            }
        }

        return (result && isRunElevated) ? TRUE : FALSE;
    }
    catch (...)
    {
        return FALSE;
    }
}

extern "C" __declspec(dllexport) BOOL WINAPI get_auto_start_task_executable_path_for_this_user(WCHAR* buffer, DWORD cchBuffer)
{
    try
    {
        HRESULT hr = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
        bool ok = false;
        if (SUCCEEDED(hr) || hr == RPC_E_CHANGED_MODE)
        {
            ok = internal_get_auto_start_task_executable_path_for_this_user(buffer, cchBuffer);
            if (SUCCEEDED(hr))
            {
                CoUninitialize();
            }
        }

        return ok ? TRUE : FALSE;
    }
    catch (...)
    {
        return FALSE;
    }
}
