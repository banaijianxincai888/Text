using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace ns
{   
	///summary
	///听力行为
	///summary 
	public class Hearing : ActionsBase
	{
        private bool reach;

        private bool startWalk;

        public override void OnStart()
        {
            reach = false;
            startWalk = false;

        }


        public override TaskStatus OnUpdate()
        {
           


            //if (reach)
            //{
            //    if (!enemyBlackBoard.anim.GetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.findLastPosPara))
            //    {
            //        enemyBlackBoard.hasHeard = false;
            //        //退出状态，清空列表
            //        enemyBlackBoard.soundHearing.infos.Clear();
            //        //听完就完了，不去玩家最好一次出现的地方了
            //        enemyBlackBoard.hasMoveToLastPlayerPos = true;
            //        return TaskStatus.Success;

            //    }

            //}

            //if (!enemyBlackBoard.anim.GetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.hearPara))
            //{
            //    enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, true);
            //    startWalk = true;
            //}
         
            //if(startWalk)
            //{
            //    if (DistanceXZ(transform.position, enemyBlackBoard.soundHearing.infos[0].emitPos) > 0.5f)
            //    {
            //        AgentRotate(enemyBlackBoard.soundHearing.infos[0].emitPos);
            //    }
            //    else
            //    {
            //        reach = true;
            //        enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, false);
            //        enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.findLastPosPara, true);
            //    }
            //}

         

            return TaskStatus.Running;
        }

      

        public override void OnEnd()
        {
            ////如果不是被翻越打断的就清空列表
            //if(!enemyBlackBoard.isObstacleInterrupt)
            //{
            //    enemyBlackBoard.soundHearing.infos.Clear();
            //    enemyBlackBoard.isObstacleInterrupt = false;
            //}
            
            //enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.hearPara, false);
            //enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.walkPara, false);
            //enemyBlackBoard.anim.SetBool(enemyBlackBoard.zombieAnimEvent.zombieAnimPara.findLastPosPara, false);

        }
    }
}

