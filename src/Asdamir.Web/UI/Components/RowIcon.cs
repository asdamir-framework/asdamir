namespace Asdamir.Web.UI.Components;

/// <summary>
/// The icons of a row's action buttons (<see cref="AsdamirRowIcon"/>). One action, one drawing, in every app: a page
/// names the action and never draws its own.
/// </summary>
public enum RowIcon
{
    /// <summary>Look at the details.</summary>
    View,

    /// <summary>Change the row.</summary>
    Edit,

    /// <summary>Make active or passive.</summary>
    Toggle,

    /// <summary>Delete the row.</summary>
    Delete,

    /// <summary>Roles or rights of a person.</summary>
    Roles,

    /// <summary>Access to apps.</summary>
    Access,

    /// <summary>Set a password.</summary>
    Password,

    /// <summary>A service key.</summary>
    Key,

    /// <summary>Switch the second sign-in step on or off.</summary>
    SecondStep,

    /// <summary>Remove a lost second step.</summary>
    ResetSecondStep,

    /// <summary>Unlock an account.</summary>
    Unlock,

    /// <summary>End the sessions.</summary>
    SignOut,

    /// <summary>Send a mail.</summary>
    Mail,

    /// <summary>Take a person out of the list; the account stays.</summary>
    RemovePerson,

    /// <summary>Run now.</summary>
    Run,

    /// <summary>Pause.</summary>
    Pause,

    /// <summary>Try again, resume or refresh.</summary>
    Retry,

    /// <summary>Past runs.</summary>
    History,

    /// <summary>Mark as resolved.</summary>
    Resolve,

    /// <summary>Download.</summary>
    Download,

    /// <summary>Show on the whole screen.</summary>
    FullScreen,

    /// <summary>Choose the row, work with it.</summary>
    Select,

    /// <summary>One place up.</summary>
    Up,

    /// <summary>One place down.</summary>
    Down,

    /// <summary>Close, or take an item off a list.</summary>
    Close,
}
