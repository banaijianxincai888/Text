using BehaviorDesigner.Runtime.Tasks;
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Playables;

namespace ns
{
    /// <summary>
    /// 搜寻行为（依次检查附近藏身处）
    /// </summary>
    public class Search : ActionsBase
    {
        public LayerMask layerMask;
        public float heightOffset = 1f;
        public float radius = 11f;

        private bool waitAnimOver;
        private bool hasArrived;
        private string para;


        public override void OnStart()
        {
            hasArrived = false;
            enemyBlackBoard.searchCompleted = false;
            waitAnimOver = false;
            enemyBlackBoard.hideoutIndex = 0;

            Collider[] tryRaycastHideouts = Physics.OverlapSphere(transform.position, radius, layerMask);
            var sortedColliders = ShuffleArray<Collider>(tryRaycastHideouts);
            foreach (Collider col in sortedColliders)
            {
                float y = Mathf.Abs(col.transform.position.y - transform.position.y);
                if (y <= heightOffset)
                {
                    HideoutInfo target = col.GetComponent<ISearchHideout>().SearchHideoutPoint();
                    enemyBlackBoard.nearbyHideouts.Add(target);
                }
            }

            enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (enemyBlackBoard.nearbyHideouts.Count == 0)
                return TaskStatus.Failure;

            // 动画等待中
            if (waitAnimOver)
            {
                if (!enemyBlackBoard.anim.GetBool(para))
                {
                    waitAnimOver = false;
                    enemyBlackBoard.hideoutIndex++;
                    if (enemyBlackBoard.hideoutIndex >= enemyBlackBoard.nearbyHideouts.Count)
                    {
                        // 所有藏身处检查完毕 → 搜索完成
                        enemyBlackBoard.OnSearchCompleted();
                       // enemyBlackBoard.currentTargetInfo = null;
                        return TaskStatus.Failure;
                    }
                    hasArrived = false;
                    enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, true);
                }
                return TaskStatus.Running;
            }

            // 已到达藏身处，处理旋转和检查动画
            if (hasArrived)
            {
                enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, false);

                if (Vector3.Angle(transform.forward, enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex].target.forward) > 0.1f)
                {
                    RotateToDirection(enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex].target.rotation);
                }
                else
                {
                    para = enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex].hideoutType switch
                    {
                        HideoutType.Desk => enemyBlackBoard.zombieAnimEvent.zombieAnimPara.searchPara[0],
                        HideoutType.Cabinet => enemyBlackBoard.zombieAnimEvent.zombieAnimPara.searchPara[1],
                        _ => null
                    };
                    enemyBlackBoard.anim.SetBool(para, true);
                    waitAnimOver = true;
                }
            }

            // 未锁定：向藏身处移动
            if (DistanceXZ(transform.position, enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex].target.position) <= 0.1f)
            {
                hasArrived = true;
                //enemyBlackBoard.currentTargetInfo = enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex];
                enemyBlackBoard.agent.enabled = false;
            }
            else
            {
                AgentRotate(enemyBlackBoard.nearbyHideouts[enemyBlackBoard.hideoutIndex].target.position);
            }

            return TaskStatus.Running;
        }


        //随机洗牌算法
        public  T[] ShuffleArray<T>(T[] array)
        {
            T[] result = (T[])array.Clone();
            System.Random rng = new System.Random();
            int n = result.Length;
            while (n > 1)
            {
                n--;
                int k = rng.Next(n + 1);
                T temp = result[k];
                result[k] = result[n];
                result[n] = temp;
            }
            return result;
        }

        public override void OnEnd()
        {
            foreach (string p in enemyBlackBoard.zombieAnimEvent.zombieAnimPara.searchPara)
            {
                enemyBlackBoard.anim.SetBool(p, false);
            }
            enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, false);

        }

        //public override void OnDrawGizmos()
        //{
        //    if (sharedTransform == null) return;
        //    Handles.color = Color.green;
        //    Handles.DrawWireDisc(sharedTransform.Value.position, Vector3.up, radius);
        //}
    }
}