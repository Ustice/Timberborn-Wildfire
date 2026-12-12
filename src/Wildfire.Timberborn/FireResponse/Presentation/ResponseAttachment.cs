using Timberborn.CharacterModelSystem;
using Timberborn.TemplateAttachmentSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal readonly record struct ResponseAttachment(Transform Transform, TemplateAttachmentVisibilityToggle Visibility)
{
    internal static ResponseAttachment Acquire(GameObject owner, CharacterModel model,
        TemplateAttachments attachments, string id, string parent)
    {
        var anchors = owner.GetComponentsInChildren<Transform>(true)
            .Where(transform => transform.name == parent).ToArray();
        if (anchors.Length != 1 || !model.Model || !anchors[0].IsChildOf(model.Model))
            throw new InvalidOperationException($"Expected exactly one {parent} below the native character model.");
        var attachment = attachments.GetOrCreateAttachment(id);
        if (attachment.Transform.parent != anchors[0])
            throw new InvalidOperationException($"{id} did not bind to the verified {parent}.");
        if (!attachment.GameObject.GetComponentsInChildren<Renderer>(true).Any())
            throw new InvalidOperationException($"{id} produced no renderers.");
        var toggle = attachment.GetVisibilityToggle();
        toggle.Hide();
        return new ResponseAttachment(attachment.Transform, toggle);
    }
}
