using UnityEngine;
using UnityEngine.UI;

public sealed class TheaterReplayButton : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r=rectTransform.rect;
        float radius=r.height/2;
        mesh.AddVert(r.center,color,Vector2.zero);
        const int steps=20;
        for(int side=0;side<2;side++)
        {
            float x=side==0?r.xMax-radius:r.xMin+radius;
            for(int j=0;j<=steps;j++)
            {
                float angle=(-90+side*180+180f*j/steps)*Mathf.Deg2Rad;
                mesh.AddVert(new Vector2(x+radius*Mathf.Cos(angle),r.center.y+radius*Mathf.Sin(angle)),color,Vector2.zero);
            }
        }
        int count=2*(steps+1);
        for(int i=1;i<=count;i++)mesh.AddTriangle(0,i%count+1,i);
    }
}
