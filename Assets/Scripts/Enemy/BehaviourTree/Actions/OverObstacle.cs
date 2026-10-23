using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;
using UnityEngine.AI;

namespace ns
{
    public class OverObstacle : ActionsBase
    {

        public override void OnStart()
        {
            enemyBlackBoard. agent.enabled = false;
            enemyBlackBoard. anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.overPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if(!enemyBlackBoard. anim.GetBool(enemyBlackBoard. zombieAnimEvent.zombieAnimPara.overPara))
            {
                enemyBlackBoard. agent.enabled = true;

                return TaskStatus.Success;
            }

          
            return TaskStatus.Running;
        }

        public override void OnEnd()
        {
             enemyBlackBoard.agent.enabled = true;
        }

    }
}