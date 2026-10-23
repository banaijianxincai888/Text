using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace ns
{   
	///summary
	///测试翻越
	///summary 
	public class TEXTVault : MonoBehaviour
	{
		public PlayableDirector d;

        private void Update()
        {
            if(Input.GetKeyDown(KeyCode.I))
			{
				d.Play();
			}
        }
    }
}

