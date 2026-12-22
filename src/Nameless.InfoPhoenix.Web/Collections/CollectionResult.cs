namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     Outcome of creating or updating a collection: the saved collection, or the validation errors.
/// </summary>
public sealed record CollectionResult(Collection? Collection, IReadOnlyList<CollectionError> Errors) {
    public bool Succeeded => Errors.Count == 0;

    public static CollectionResult Success(Collection collection) => new(collection, []);

    public static CollectionResult Failure(params CollectionError[] errors) => new(null, errors);
}
