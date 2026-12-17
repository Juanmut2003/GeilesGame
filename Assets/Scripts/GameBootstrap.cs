using UnityEngine;

public static class GameBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (Object.FindObjectOfType<PlayerController>() != null)
            return;

        Camera cam = Camera.main;
        if (cam == null)
        {
            cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
        }

        WorldBuilder.Build();

        GameObject player = new GameObject("Player");
        player.transform.position = new Vector3(0, 0.05f, 0);
        player.AddComponent<CharacterBuilder>();
        player.AddComponent<PlayerController>();

        if (cam.GetComponent<AudioListener>() == null && Object.FindObjectOfType<AudioListener>() == null)
            cam.gameObject.AddComponent<AudioListener>();

        new GameObject("HUD", typeof(RectTransform)).AddComponent<GameHUD>().Init(player);

        var follow = cam.gameObject.AddComponent<CameraFollow>();
        follow.target = player.transform;
        cam.transform.position = player.transform.position + follow.offset;
        cam.transform.LookAt(player.transform.position + Vector3.up);
    }
}
