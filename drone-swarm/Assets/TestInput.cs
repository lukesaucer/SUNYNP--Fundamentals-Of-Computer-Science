using UnityEngine;

public class TestInput : MonoBehaviour {
    void Update() {
        if (Input.GetKeyDown(KeyCode.M)) {
            Debug.Log("M key pressed in TestInput!");
        }
    }
}
