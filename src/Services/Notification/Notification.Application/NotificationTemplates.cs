using System.Globalization;
using Notification.Application.Abstractions;

namespace Notification.Application;

internal static class NotificationTemplates
{
    public const string HrRole = "HR";

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string CreatedSubject(ExpenseDetails e) => $"New expense request waiting for approval: {Amount(e)}";

    public static string CreatedBody(ExpenseDetails e) =>
        $"{e.RequesterName} submitted a {e.Category} expense of {Amount(e)}{InTry(e)}. Please review it.";

    public static string ApprovedSubject(ExpenseDetails e) => $"Your expense request was approved: {Amount(e)}";

    public static string ApprovedBody(ExpenseDetails e) => $"Your {e.Category} expense of {Amount(e)} has been approved.";

    public static string RejectedSubject(ExpenseDetails e) => $"Your expense request was rejected: {Amount(e)}";

    public static string RejectedBody(ExpenseDetails e, string reason) =>
        $"Your {e.Category} expense of {Amount(e)} has been rejected. Reason: {reason}";

    private static string Amount(ExpenseDetails e) => string.Create(Culture, $"{e.Amount:0.00} {e.Currency}");

    private static string InTry(ExpenseDetails e) =>
        e.AmountInTry is { } amount && e.Currency != "TRY" ? string.Create(Culture, $" ({amount:0.00} TRY)") : string.Empty;
}
