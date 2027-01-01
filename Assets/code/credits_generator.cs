using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class credits_generator : MonoBehaviour
{
    public UnityEngine.UI.Text git_contributors;

    private void OnEnable()
    {
        if (git_contributors != null)
        {
            git_contributors.text = version_control.info.contributors;
            StartCoroutine(rebuild_layout());
        }
    }

    IEnumerator rebuild_layout()
    {
        rebuild_now();
        yield return null;
        rebuild_now();
    }

    void rebuild_now()
    {
        Canvas.ForceUpdateCanvases();
        if (git_contributors != null)
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(git_contributors.rectTransform);
        var rt = transform as RectTransform;
        if (rt != null)
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
    }
}
