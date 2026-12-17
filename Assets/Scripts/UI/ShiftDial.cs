using UnityEngine;

// Draw once per shift. The red sector covers the final minute of this house.
internal static class ShiftDial
{
    public static Texture2D Draw(float limit)
    {
        const int size = 512;
        var texture = new Texture2D(size,size,TextureFormat.RGBA32,true) { wrapMode=TextureWrapMode.Clamp };
        var pixels = new Color32[size*size];
        const float turn = Mathf.PI * 2;
        for (int i=0; i<pixels.Length; i++)
        {
            float x=(i%size-255.5f)/256f, y=(i/size-255.5f)/256f;
            float angle=Mathf.Repeat(Mathf.Atan2(x,y),turn);
            float edge=Mathf.Repeat(angle+turn/40,turn/20)-turn/40;
            float r=Mathf.Sqrt(x*x+y*y)*Mathf.Cos(edge);
            float light=.78f+.21f*Mathf.Cos(angle-edge+.68f);
            Color brass=new Color(.9f,.65f,.27f);
            Color ink=new Color(.17f,.13f,.09f);
            Color color=Color.clear;
            float ring=Mathf.Sqrt(x*x+(y-.802f)*(y-.802f));
            if (ring>.149f && ring<.196f) color=brass*light;
            if (Mathf.Abs(x)<.104f && y>.69f && y<.9f) color=brass*(.7f+Mathf.Repeat(x*36,1)*.3f);
            if (Mathf.Abs(.8f*x-.6f*y)<.077f && .6f*x+.8f*y>.68f && .6f*x+.8f*y<.91f) color=brass;
            if (r<.824f) color=ink;
            if (r<.802f) color=brass*light;
            if (r<.778f) color=new Color(.37f,.415f,.29f)*light;
            if (r<.685f) color=ink;
            if (r<.654f)
            {
                color=new Color(.94f,.855f,.68f);
                if (angle<turn*60f/limit && r>.47f) color=new Color(.87f,.23f,.14f);
                float tick=angle*60/turn;
                bool major=Mathf.RoundToInt(tick)%5==0;
                if (r>(major?.49f:.565f) && Mathf.Abs(tick-Mathf.Round(tick))<(major?.24f:.12f)) color=ink;
            }
            float dx=Mathf.Abs(x)-.512f, dy=Mathf.Abs(y)-.512f;
            if(dx*dx+dy*dy<.0017f) color=brass;
            if(color.a>0) color.a=1;
            pixels[i]=color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true,true);
        return texture;
    }
}
