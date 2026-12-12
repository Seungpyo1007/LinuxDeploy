using System;

namespace LinuxDeploy.App.Wizard
{
    /// <summary>One screen of the install wizard.</summary>
    public interface IWizardStep
    {
        string Title { get; }

        string Subtitle { get; }

        /// <summary>Called every time the step is shown.</summary>
        void Enter(WizardState state);

        /// <summary>
        /// Stores the step's answers in <paramref name="state"/>. Returns null
        /// when the wizard may move on, otherwise the message to show.
        /// </summary>
        string Leave(WizardState state);
    }

    /// <summary>A step whose title or subtitle can change while it is shown.</summary>
    public interface IDynamicHeader
    {
        event EventHandler HeaderChanged;
    }
}
