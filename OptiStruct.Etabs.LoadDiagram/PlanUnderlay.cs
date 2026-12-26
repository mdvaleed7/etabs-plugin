namespace CSiNET8PluginExample1;

internal sealed record PlanUnderlay(double LevelMm,byte[] Png,int Width,int Height,
    double U1,double V1,double U2,double V2,double X1,double Y1,double X2,double Y2,string Name)
{
    internal (double A,double B,double Tx,double Ty) Transform()
    {
        double du=U2-U1,dv=V2-V1,dx=X2-X1,dy=Y2-Y1,den=du*du+dv*dv;
        if(!double.IsFinite(den)||den<4||!double.IsFinite(dx)||!double.IsFinite(dy)||dx*dx+dy*dy<1e-12)
            throw new InvalidDataException("Invalid calibration.");
        double a=(dx*du-dy*dv)/den,b=(dx*dv+dy*du)/den;
        return (a,b,X1-a*U1-b*V1,Y1-b*U1+a*V1);
    }
}
