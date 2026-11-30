using UnityEngine;

namespace OnlyUp
{
    /// <summary>Ajdarhoning qanot qoqish tezligi; bir nechtasi bir vaqtda bir xil qoqmasin deb fazasi suriladi.</summary>
    public class WingFlap : MonoBehaviour
    {
        public float speed = 1f;

        void Start()
        {
            var animation = GetComponentInChildren<Animation>();
            if (animation == null || animation.clip == null) return;
            var state = animation[animation.clip.name];
            state.speed = speed * 0.5f;
            state.time = Mathf.Repeat(transform.position.x * 0.137f, state.length);
        }
    }
}
