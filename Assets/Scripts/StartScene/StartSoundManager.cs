using System.Collections;
using UnityEngine;

namespace ns
{   
	///summary
	///开始场景管理器
	///summary 
	public class StartSoundManager : MonoBehaviour
	{
		public AK.Wwise.RTPC GlobalVolume;

		public AK.Wwise.Event BGM;

		public AK.Wwise.Event breath;

	

        private void Start()
        {
			GlobalVolume.SetGlobalValue(100);
           StartCoroutine(WaitForWWise());
        }

        private IEnumerator WaitForWWise()
        {
            // 1. 等待引擎初始化
            while (!AkUnitySoundEngine.IsInitialized())
                yield return null;

            // 2. 显式加载 Bank，并等待加载完成
            // 注意：这里使用 AkBankManager.LoadBank 并配合一个轮询，或者使用 AK.Wwise.Bank 的 Load 回调
            // 简单起见，这里用 LoadBank 后轮询一个状态，或者直接等待一个短时间作为缓冲
            AkUnitySoundEngine.LoadBank("Main", out _);

            // 轮询 Bank 是否加载完成（如果集成提供了 IsBankLoaded 之类的 API）
            // 如果没有直接 API，可以等待一到两帧作为缓冲，但更推荐用回调或检查状态
            yield return null;
            yield return null; // 多等一帧，确保加载回调有机会执行

            // 3. 在 Bank 就绪后，再设置 RTPC 和 Post Event
            GlobalVolume.SetGlobalValue(100); // 确保 RTPC 在 Bank 加载后设置
            BGM.Post(gameObject);
            breath.Post(gameObject);
        }

        public void Cancel()
		{
			BGM.Stop(gameObject, 1500, AkCurveInterpolation.AkCurveInterpolation_Log1);
			breath.Stop(gameObject, 1500, AkCurveInterpolation.AkCurveInterpolation_Log1);
		}

    }
}

