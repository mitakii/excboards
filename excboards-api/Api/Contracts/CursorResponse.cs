namespace excboards_api.Contracts;

/// <param name="NextCursor">Null when there are no more items.</param>
/// <param name="TotalCount">Only set on the first page (no cursor in the request), and only by lists that
/// still count (admin, tags, users). Board lists leave it null: an exact COUNT on every first page was one
/// of the hottest queries in the load test.</param>
public record CursorResponse<T>(List<T> Result, string? NextCursor, int? TotalCount);
