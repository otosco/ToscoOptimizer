using System.Globalization;
using System.Runtime.InteropServices;

namespace Tosco.Core.Nvidia;

public enum NvApiDisponibilidade
{
    Disponivel,
    /// <summary>nvapi64.dll não existe (driver NVIDIA ausente ou incompleto).</summary>
    SemBiblioteca,
    /// <summary>A DLL existe, mas o driver não encontrou GPU NVIDIA ativa.</summary>
    SemGpu,
    /// <summary>A DLL existe, mas a inicialização ou as funções DRS falharam.</summary>
    Erro
}

/// <summary>Estado de um setting no Base Profile. EhPadraoDriver = valor igual ao predefinido pelo driver (sem override do usuário).</summary>
public sealed record NvDrsEstado(bool Encontrado, bool EhPadraoDriver, uint Valor);

public sealed class NvApiException : Exception
{
    public int Status { get; }
    public NvApiException(string mensagem, int status = 0) : base(mensagem) => Status = status;
}

/// <summary>
/// Abstração sobre o DRS (Driver Settings) da NvAPI, perfil global "Base Profile". A implementação real
/// (<see cref="NvApiDrs"/>) fala com o nvapi64.dll já instalado; os testes usam um fake.
/// </summary>
public interface INvApiDrs
{
    NvApiDisponibilidade Disponibilidade { get; }
    /// <summary>Texto (no idioma ativo) explicando por que a API não está disponível; null quando disponível.</summary>
    string? MotivoIndisponivel { get; }
    /// <summary>Lê o setting no Base Profile. Setting inexistente no perfil retorna Encontrado=false.</summary>
    NvDrsEstado Ler(uint settingId);
    /// <summary>Grava um valor DWORD no Base Profile e persiste (SaveSettings).</summary>
    void Gravar(uint settingId, uint valor);
    /// <summary>Remove o override do usuário: volta ao valor predefinido do driver (ou remove o setting) e persiste.</summary>
    void RestaurarPadrao(uint settingId);
}

/// <summary>Implementação nula usada quando nenhuma NvAPI é fornecida (sem GPU NVIDIA, testes de outros módulos).</summary>
public sealed class NvApiIndisponivel : INvApiDrs
{
    public NvApiDisponibilidade Disponibilidade => NvApiDisponibilidade.SemBiblioteca;
    public string? MotivoIndisponivel => Loc.T("A API do driver NVIDIA não está disponível.");
    public NvDrsEstado Ler(uint settingId) => throw new NvApiException(MotivoIndisponivel!);
    public void Gravar(uint settingId, uint valor) => throw new NvApiException(MotivoIndisponivel!);
    public void RestaurarPadrao(uint settingId) => throw new NvApiException(MotivoIndisponivel!);
}

/// <summary>Setting DRS que o Tosco sabe aplicar: id público, nome do driver e valores que o Tosco grava.</summary>
public sealed record NvDrsSettingDef(uint Id, string Nome, uint[] ValoresAplicaveis);

/// <summary>Lista fechada dos settings DRS suportados (ids e valores públicos; ver docs/NVIDIA_DRS.md para a origem de cada um).</summary>
public static class NvDrsSettings
{
    /// <summary>PREFERRED_PSTATE_ID: "Power management mode". 1 = Prefer maximum performance.</summary>
    public const uint PreferredPstate = 0x1057EB71;
    public const uint PreferredPstateMaxPerformance = 1;
    /// <summary>VSYNCMODE_ID: "Vertical sync". 0x08416747 = Force off.</summary>
    public const uint VsyncMode = 0x00A879CF;
    public const uint VsyncForceOff = 0x08416747;
    /// <summary>PRERENDERLIMIT_ID: "Maximum pre-rendered frames". 1 = um quadro.</summary>
    public const uint PrerenderLimit = 0x007BA09E;
    /// <summary>REFRESH_RATE_OVERRIDE_ID: "Preferred refresh rate". 1 = Highest available.</summary>
    public const uint RefreshRateOverride = 0x0064B541;
    public const uint RefreshHighestAvailable = 1;
    /// <summary>"Shader disk cache maximum size" (nome oficial devolvido pelo driver). 0xFFFFFFFF = máximo do campo (sem limite prático).</summary>
    public const uint ShaderCacheSize = 0x00AC8497;
    public const uint ShaderCacheUnlimited = 0xFFFFFFFF;

    public static IReadOnlyList<NvDrsSettingDef> Conhecidos { get; } = new[]
    {
        new NvDrsSettingDef(ShaderCacheSize, "SHADER_DISK_CACHE_MAX_SIZE (Shader disk cache maximum size)", new[] { ShaderCacheUnlimited }),
        new NvDrsSettingDef(PreferredPstate, "PREFERRED_PSTATE (Power management mode)", new[] { PreferredPstateMaxPerformance }),
        new NvDrsSettingDef(VsyncMode, "VSYNCMODE (Vertical sync)", new[] { VsyncForceOff }),
        new NvDrsSettingDef(PrerenderLimit, "PRERENDERLIMIT (Maximum pre-rendered frames)", new[] { 1u }),
        new NvDrsSettingDef(RefreshRateOverride, "REFRESH_RATE_OVERRIDE (Preferred refresh rate)", new[] { RefreshHighestAvailable })
    };

    public static NvDrsSettingDef? Buscar(uint id) => Conhecidos.FirstOrDefault(s => s.Id == id);

    /// <summary>Aceita "0x1057EB71" (hex com prefixo) ou decimal.</summary>
    public static bool TentaParseId(string? s, out uint id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id)
            : uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
    }

    public static string Chave(uint id) => "0x" + id.ToString("x8", CultureInfo.InvariantCulture);

    /// <summary>True para o setting de energia (mantém clocks altos: mais consumo e calor).</summary>
    public static bool AfetaEnergia(uint id) => id == PreferredPstate;
}

/// <summary>
/// NvAPI real via nvapi64.dll do próprio driver instalado (LoadLibrary + nvapi_QueryInterface, sem binários de terceiros).
/// Cada operação abre uma sessão DRS curta, lê/grava o Base Profile e fecha a sessão.
/// </summary>
public sealed class NvApiDrs : INvApiDrs
{
    // ---- IDs de função do nvapi_QueryInterface (publicamente documentados por wrappers open source) ----
    private const uint FnInitialize = 0x0150E828;
    private const uint FnGetErrorMessage = 0x6C2D048C;
    private const uint FnCreateSession = 0x0694D52E;
    private const uint FnDestroySession = 0xDAD9CFF8;
    private const uint FnLoadSettings = 0x375DBD6B;
    private const uint FnSaveSettings = 0xFCBC7E14;
    private const uint FnGetBaseProfile = 0xDA8466A0;
    private const uint FnGetSetting = 0x73BF8338;
    private const uint FnSetSetting = 0x577DD202;
    private const uint FnRestoreProfileDefaultSetting = 0x53F0381E;
    private const uint FnDeleteProfileSetting = 0xE4A26362;
    private const uint FnGetSettingNameFromId = 0xD61CBE6E;

    private const int StatusOk = 0;
    private const int StatusDeviceNotFound = -6;
    private const int StatusSettingNotFound = -160;
    private const int StatusInvalidUserPrivilege = -137;

    // ---- layout de NVDRS_SETTING_V1 (todos os campos alinhados em 4 bytes) ----
    private const int UnicodeStringBytes = 2048 * 2;
    private const int ValueUnionBytes = 4 + 4096;                 // binaryValue {u32 len; u8 data[4096]}
    private const int OffId = 4 + UnicodeStringBytes;             // após version + settingName
    private const int OffType = OffId + 4;
    private const int OffLocation = OffType + 4;
    private const int OffIsCurrentPredefined = OffLocation + 4;
    private const int OffIsPredefinedValid = OffIsCurrentPredefined + 4;
    private const int OffPredefined = OffIsPredefinedValid + 4;
    private const int OffCurrent = OffPredefined + ValueUnionBytes;
    private const int SettingSize = OffCurrent + ValueUnionBytes;
    private const uint SettingVersion = (uint)SettingSize | (1u << 16);
    private const int TypeDword = 0;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr QueryInterfaceFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetErrorMessageFn(int status, IntPtr buffer64);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateSessionFn(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SessionFn(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetBaseProfileFn(IntPtr session, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetSettingFn(IntPtr session, IntPtr profile, uint id, IntPtr setting, IntPtr size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetSettingFn(IntPtr session, IntPtr profile, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ProfileSettingFn(IntPtr session, IntPtr profile, uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetSettingNameFn(uint id, IntPtr unicode2048);

    private readonly object _gate = new();
    private bool _iniciou;
    private NvApiDisponibilidade _disp;
    private string _detalhe = "";
    private GetErrorMessageFn? _errMsg;
    private CreateSessionFn _create = null!;
    private SessionFn _destroy = null!, _load = null!, _save = null!;
    private GetBaseProfileFn _base = null!;
    private GetSettingFn _get = null!;
    private SetSettingFn _set = null!;
    private ProfileSettingFn _restore = null!, _delete = null!;
    private GetSettingNameFn? _nome;

    public NvApiDisponibilidade Disponibilidade { get { Iniciar(); return _disp; } }

    public string? MotivoIndisponivel
    {
        get
        {
            Iniciar();
            return _disp switch
            {
                NvApiDisponibilidade.Disponivel => null,
                NvApiDisponibilidade.SemBiblioteca => Loc.T("nvapi64.dll não foi encontrada (driver NVIDIA ausente ou incompleto)."),
                NvApiDisponibilidade.SemGpu => Loc.T("O driver NVIDIA não encontrou nenhuma GPU NVIDIA ativa."),
                _ => Loc.T("A API do driver NVIDIA não pôde ser iniciada: {0}", _detalhe)
            };
        }
    }

    private static T Fn<T>(QueryInterfaceFn q, uint id) where T : Delegate
    {
        var p = q(id);
        if (p == IntPtr.Zero) throw new EntryPointNotFoundException($"nvapi_QueryInterface(0x{id:X8})");
        return Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    private void Iniciar()
    {
        lock (_gate)
        {
            if (_iniciou) return;
            _iniciou = true;
            try
            {
                var dll = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
                if (!File.Exists(dll)) { _disp = NvApiDisponibilidade.SemBiblioteca; return; }
                if (!NativeLibrary.TryLoad(dll, out var h)) { _disp = NvApiDisponibilidade.SemBiblioteca; return; }
                var q = Marshal.GetDelegateForFunctionPointer<QueryInterfaceFn>(NativeLibrary.GetExport(h, "nvapi_QueryInterface"));
                var init = Fn<InitializeFn>(q, FnInitialize);
                var st = init();
                if (st == StatusDeviceNotFound) { _disp = NvApiDisponibilidade.SemGpu; return; }
                if (st != StatusOk) { _disp = NvApiDisponibilidade.Erro; _detalhe = $"NvAPI_Initialize = {st}"; return; }
                var ptrMsg = q(FnGetErrorMessage);
                if (ptrMsg != IntPtr.Zero) _errMsg = Marshal.GetDelegateForFunctionPointer<GetErrorMessageFn>(ptrMsg);
                _create = Fn<CreateSessionFn>(q, FnCreateSession);
                _destroy = Fn<SessionFn>(q, FnDestroySession);
                _load = Fn<SessionFn>(q, FnLoadSettings);
                _save = Fn<SessionFn>(q, FnSaveSettings);
                _base = Fn<GetBaseProfileFn>(q, FnGetBaseProfile);
                _get = Fn<GetSettingFn>(q, FnGetSetting);
                _set = Fn<SetSettingFn>(q, FnSetSetting);
                _restore = Fn<ProfileSettingFn>(q, FnRestoreProfileDefaultSetting);
                _delete = Fn<ProfileSettingFn>(q, FnDeleteProfileSetting);
                var pn = q(FnGetSettingNameFromId);
                if (pn != IntPtr.Zero) _nome = Marshal.GetDelegateForFunctionPointer<GetSettingNameFn>(pn);
                _disp = NvApiDisponibilidade.Disponivel;
            }
            catch (Exception ex)
            {
                _disp = NvApiDisponibilidade.Erro;
                _detalhe = ex.Message;
            }
        }
    }

    private string Mensagem(int status)
    {
        if (status == StatusInvalidUserPrivilege) return Loc.T("a gravação no driver exige executar o Tosco como administrador");
        string? txt = null;
        if (_errMsg != null)
        {
            var buf = Marshal.AllocHGlobal(64);
            try { if (_errMsg(status, buf) == StatusOk) txt = Marshal.PtrToStringAnsi(buf); }
            catch { /* sem texto: usa só o código */ }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return string.IsNullOrWhiteSpace(txt) ? $"NvAPI {status}" : $"{txt} ({status})";
    }

    private void Check(int status, string etapa)
    {
        if (status != StatusOk) throw new NvApiException(Loc.T("NvAPI {0} falhou: {1}", etapa, Mensagem(status)), status);
    }

    private void ExigirDisponivel()
    {
        if (Disponibilidade != NvApiDisponibilidade.Disponivel) throw new NvApiException(MotivoIndisponivel!);
    }

    private (IntPtr session, IntPtr profile) Abrir()
    {
        ExigirDisponivel();
        Check(_create(out var s), "DRS_CreateSession");
        try
        {
            Check(_load(s), "DRS_LoadSettings");
            Check(_base(s, out var p), "DRS_GetBaseProfile");
            return (s, p);
        }
        catch { _destroy(s); throw; }
    }

    /// <summary>Nome oficial do setting segundo o próprio driver; null se o driver não o reconhece.</summary>
    public string? NomeNoDriver(uint settingId)
    {
        ExigirDisponivel();
        if (_nome is null) return null;
        var buf = Marshal.AllocHGlobal(UnicodeStringBytes);
        try
        {
            if (_nome(settingId, buf) != StatusOk) return null;
            return Marshal.PtrToStringUni(buf);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public NvDrsEstado Ler(uint settingId)
    {
        lock (_gate)
        {
            var (s, p) = Abrir();
            var buf = Marshal.AllocHGlobal(SettingSize);
            try
            {
                for (int i = 0; i < SettingSize; i += 4) Marshal.WriteInt32(buf, i, 0);
                Marshal.WriteInt32(buf, 0, unchecked((int)SettingVersion));
                var st = _get(s, p, settingId, buf, IntPtr.Zero);
                if (st == StatusSettingNotFound) return new NvDrsEstado(false, true, 0);
                Check(st, "DRS_GetSetting");
                var predefinido = Marshal.ReadInt32(buf, OffIsCurrentPredefined) != 0;
                return new NvDrsEstado(true, predefinido, unchecked((uint)Marshal.ReadInt32(buf, OffCurrent)));
            }
            finally { Marshal.FreeHGlobal(buf); _destroy(s); }
        }
    }

    public void Gravar(uint settingId, uint valor)
    {
        lock (_gate)
        {
            ExigirDisponivel();
            if (_nome != null && NomeNoDriver(settingId) is null)
                throw new NvApiException(Loc.T("O driver NVIDIA não reconhece o setting {0}.", NvDrsSettings.Chave(settingId)));
            var (s, p) = Abrir();
            var buf = Marshal.AllocHGlobal(SettingSize);
            try
            {
                for (int i = 0; i < SettingSize; i += 4) Marshal.WriteInt32(buf, i, 0);
                Marshal.WriteInt32(buf, 0, unchecked((int)SettingVersion));
                Marshal.WriteInt32(buf, OffId, unchecked((int)settingId));
                Marshal.WriteInt32(buf, OffType, TypeDword);
                Marshal.WriteInt32(buf, OffCurrent, unchecked((int)valor));
                Check(_set(s, p, buf), "DRS_SetSetting");
                Check(_save(s), "DRS_SaveSettings");
            }
            finally { Marshal.FreeHGlobal(buf); _destroy(s); }
        }
    }

    public void RestaurarPadrao(uint settingId)
    {
        lock (_gate)
        {
            var (s, p) = Abrir();
            try
            {
                var st = _restore(s, p, settingId);
                if (st != StatusOk)
                {
                    // Setting sem valor predefinido: remove o override do perfil.
                    var st2 = _delete(s, p, settingId);
                    if (st2 != StatusOk && st2 != StatusSettingNotFound) Check(st2, "DRS_DeleteProfileSetting");
                    if (st2 == StatusSettingNotFound && st != StatusSettingNotFound) Check(st, "DRS_RestoreProfileDefaultSetting");
                }
                Check(_save(s), "DRS_SaveSettings");
            }
            finally { _destroy(s); }
        }
    }
}
