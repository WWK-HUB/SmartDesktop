using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

public sealed partial class JsonStore
{
    public async Task<Result<Unit>> SaveTemplateAsync(LayoutTemplate template,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invalid = ValidateTemplate(template);
            if (invalid is not null) return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, invalid);

            var path = Path.Combine(_paths.Templates, TemplateFileName(template.TemplateId));
            byte[] bytes;
            try
            {
                var envelope = new TemplateEnvelope(ContractVersion.Schema, ContractJson.Checksum(template), template);
                bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, ContractJson.Options);
            }
            catch (JsonException ex)
            {
                return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "模板无法序列化：" + ex.Message);
            }
            if (bytes.Length > _options.MaxTemplateBytes)
                return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "模板超过允许的大小上限，未写入。");

            byte[]? previous = null;
            var attempted = false;
            async Task RollbackAsync()
            {
                if (!attempted) return;
                if (previous is null) { TryDelete(path); return; }
                await _fs.WriteAtomicAsync(path, previous, CancellationToken.None);
            }
            try
            {
                var isNew = !_fs.FileExists(path);
                if (!isNew)
                {
                    previous = await _fs.ReadAllBytesAsync(path, _options.MaxTemplateBytes, cancellationToken);
                    if ((await ReadTemplateFileAsync(path, template.TemplateId, cancellationToken)).Template is null)
                        return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "原模板损坏或版本不支持；未覆盖。");
                }
                if (isNew && CountTemplates() >= _options.MaxTemplates)
                    return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "模板数量已达到上限。");

                _fs.CreateDirectory(_paths.Templates);
                attempted = true;
                await _fs.WriteAtomicAsync(path, bytes, cancellationToken);

                var readBack = await ReadTemplateFileAsync(path, template.TemplateId, cancellationToken);
                if (readBack.Template is null || ContractJson.Checksum(readBack.Template) != ContractJson.Checksum(template))
                {
                    await RollbackAsync();
                    return Result<Unit>.Failure(ErrorCodes.StorageCorrupt,
                        "模板保存后复读校验失败：" + (readBack.Reason ?? "内容不一致"));
                }

                return Result<Unit>.Success(new Unit(), "模板已保存并通过复读校验。");
            }
            catch (OperationCanceledException)
            {
                try { await RollbackAsync(); } catch (Exception ex) when (IsStorageFailure(ex)) { }
                throw;
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                try { await RollbackAsync(); }
                catch (Exception rollback) when (IsStorageFailure(rollback))
                {
                    return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "写入及回滚模板失败：" + rollback.Message);
                }
                return Result<Unit>.Failure(ErrorCodes.StorageCorrupt, "写入模板失败：" + ex.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Result<LayoutTemplate[]>> ListTemplatesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var templates = new List<LayoutTemplate>();
            foreach (var file in _fs.EnumerateFiles(_paths.Templates, TemplatePattern))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var inspected = await ReadTemplateFileAsync(file, expectedTemplateId: null, cancellationToken);
                if (inspected.Template is not null) templates.Add(inspected.Template);
            }
            return Result<LayoutTemplate[]>.Success(
                [.. templates.OrderBy(t => t.TemplateId, StringComparer.Ordinal).Select(ContractJson.Clone)]);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return Result<LayoutTemplate[]>.Failure(ErrorCodes.StorageCorrupt, "读取模板目录失败：" + ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Result<LayoutTemplate>> LoadTemplateAsync(string templateId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(templateId))
                return Result<LayoutTemplate>.Failure(ErrorCodes.StorageCorrupt, "模板编号为空。");

            var path = Path.Combine(_paths.Templates, TemplateFileName(templateId));
            var inspected = await ReadTemplateFileAsync(path, templateId, cancellationToken);
            return inspected.Template is null
                ? Result<LayoutTemplate>.Failure(ErrorCodes.StorageCorrupt, inspected.Reason ?? "模板不可用。")
                : Result<LayoutTemplate>.Success(ContractJson.Clone(inspected.Template), "模板已读取并通过校验。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return Result<LayoutTemplate>.Failure(ErrorCodes.StorageCorrupt, "读取模板失败：" + ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(LayoutTemplate? Template, string? Reason)> ReadTemplateFileAsync(string path,
        string? expectedTemplateId, CancellationToken cancellationToken)
    {
        if (!_fs.FileExists(path)) return (null, "模板文件缺失");

        byte[] bytes;
        try
        {
            if (_fs.GetFileLength(path) > _options.MaxTemplateBytes) return (null, "模板文件超过大小上限");
            bytes = await _fs.ReadAllBytesAsync(path, _options.MaxTemplateBytes, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return (null, "模板文件超过大小上限");
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return (null, "模板文件无法读取");
        }

        TemplateEnvelope? envelope;
        try
        {
            CheckJson(bytes);
            envelope = JsonSerializer.Deserialize<TemplateEnvelope>(bytes, StorageJson);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return (null, "模板 JSON 损坏");
        }
        if (envelope is null || envelope.Template is null) return (null, "模板 JSON 为空");
        if (envelope.SchemaVersion != ContractVersion.Schema)
            return (null, $"不支持的模板版本 {envelope.SchemaVersion}");
        if (!string.Equals(envelope.Checksum, ContractJson.Checksum(envelope.Template), StringComparison.Ordinal))
            return (null, "模板校验和不匹配");
        if (expectedTemplateId is not null &&
            !string.Equals(envelope.Template.TemplateId, expectedTemplateId, StringComparison.Ordinal))
            return (null, "模板编号与文件名不一致");
        if (string.IsNullOrWhiteSpace(envelope.Template.TemplateId) ||
            !string.Equals(Path.GetFileName(path), TemplateFileName(envelope.Template.TemplateId), StringComparison.Ordinal))
            return (null, "模板编号与文件名不一致");
        var invalid = ValidateTemplate(envelope.Template);
        return invalid is null ? (envelope.Template, null) : (null, invalid);
    }

    private int CountTemplates() => _fs.EnumerateFiles(_paths.Templates, TemplatePattern).Count;

    private static string? ValidateTemplate(LayoutTemplate template)
    {
        if (string.IsNullOrWhiteSpace(template.TemplateId)) return "模板编号为空。";
        if (template.TemplateId.Length > 128) return "模板编号过长。";
        if (template.TemplateId.Any(char.IsControl)) return "模板编号包含控制字符。";
        if (template.Name is null || template.Name.Length > 200) return "模板名称过长。";
        if (template.SchemaVersion != ContractVersion.Schema) return $"不支持的模板版本 {template.SchemaVersion}。";
        if (!Enum.IsDefined(template.Mode)) return "模板模式无效。";
        if (template.CategoryOrder is null || template.CategoryOrder.Length == 0) return "模板缺少类别顺序。";
        if (template.CategoryOrder.Any(string.IsNullOrEmpty) ||
            template.CategoryOrder.Distinct(StringComparer.Ordinal).Count() != template.CategoryOrder.Length)
            return "模板类别顺序重复或为空。";
        if (template.Regions is null) return "模板缺少区域。";
        if (template.Regions.Any(r => r is null || string.IsNullOrEmpty(r.CategoryId) || r.Width <= 0 ||
                                      r.Height <= 0 || r.Col < 0 || r.Row < 0))
            return "模板区域无效。";
        if (template.LockedPersistentKeys is null) return "模板缺少锁定键列表。";
        return null;
    }

    /// <summary>User text never names a file: the id is hashed to a fixed-size hexadecimal name.</summary>
    private static string TemplateFileName(string templateId)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(templateId));
        return "tpl-" + Convert.ToHexStringLower(digest) + ".json";
    }
}
