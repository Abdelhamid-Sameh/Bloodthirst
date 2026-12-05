using UnityEngine;

/// <summary>
/// Room 4 (Ali): the desert road to the castle is the only way on. Invisible walls run along both sides of the road
/// (always on), and a wall closes behind the vampire once he reaches the desert (the Desert stage), so the walk to the
/// castle is one way. The walls only stop the vampire's CharacterController; his followers walk on the NavMesh behind him.
/// </summary>
public class OneWayRoad : MonoBehaviour
{
    [Tooltip("Closes behind him when the Desert stage begins.")]
    public Collider backWall;

    void Start()
    {
        if (backWall != null) backWall.enabled = false;
        var director = Level2Director.Instance;
        if (director == null) return;
        director.onStageChanged.AddListener(OnStage);
        OnStage(director.Current);
    }

    void OnDestroy()
    {
        if (Level2Director.Instance != null) Level2Director.Instance.onStageChanged.RemoveListener(OnStage);
    }

    void OnStage(Level2Director.Stage stage)
    {
        if (backWall != null) backWall.enabled = stage >= Level2Director.Stage.Desert;
    }
}
