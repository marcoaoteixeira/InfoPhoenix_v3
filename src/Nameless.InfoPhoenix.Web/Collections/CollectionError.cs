namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     Why a collection could not be saved. Each value has a <c>Collections_Error_&lt;value&gt;</c> text in Strings.resx.
/// </summary>
public enum CollectionError {
    NameRequired,
    NameTaken,
    PathRequired,
    PathInvalid,
    PathNotFound,
    PathTaken,
    NotFound
}
