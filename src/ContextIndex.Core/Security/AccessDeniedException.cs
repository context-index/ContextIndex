namespace ContextIndex.Core.Security;

/// <summary>The caller is authenticated but lacks the permission for the operation.</summary>
public sealed class AccessDeniedException(string message) : Exception(message);

/// <summary>The requested resource does not exist (or is invisible to the caller).</summary>
public sealed class NotFoundException(string message) : Exception(message);
