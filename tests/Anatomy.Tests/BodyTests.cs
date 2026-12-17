using Anatomy.Bodies;
using Anatomy.Contracts;

public sealed class BodyTests
{
    public void RegionsFollowBoneAndPosition()
    {
        Check.Equal(BodyRegion.Foot, CbbeRegions.Region(new(6, 5, 3), "LLeg_Toe1"), "pé");
        Check.Equal(BodyRegion.Knee, CbbeRegions.Region(new(8, 1, 40), "LLeg_Calf_skin"), "joelho");
        Check.Equal(BodyRegion.Forearm, CbbeRegions.Region(new(30, 0, 88), "LArm_ForeArm1"), "o antebraço vem antes do braço");
        Check.Equal(BodyRegion.Glute, CbbeRegions.Region(new(5, -6, 72), "LButtFat_skin"), "glúteo");
        Check.Equal(BodyRegion.UpperBack, CbbeRegions.Region(new(3, -6, 100), "Chest_Rear_Skin"), "costas altas");
        Check.Equal(BodyRegion.BustCenter, CbbeRegions.Region(new(1, 6, 100), "Chest_skin"), "centro do busto");
    }

    public void SkinIsRecognizedByShape()
    {
        var detector = new SkinDetector(Shapes.Tube(8, 0, 50));
        Check.Near(1, detector.Agreement(Shapes.Tube(8, 0, 50, name: "sem nome de pele")), 0, "o próprio corpo");
        Check.Near(0, detector.Agreement(Shapes.Tube(8.1, 0, 50)), 0, "roupa colada");
    }

    /// Cada roupa é medida no corpo que ela não atravessa, e o corpo de referência vence os empates.
    public void FitterPicksTheBodyTheGarmentWasMadeFor()
    {
        BodyModel Cylinder(double radius) => Shapes.Body(Shapes.Tube(radius, 0, 40), _ => BodyRegion.Waist);
        var fitter = new BodyFitter([Cylinder(6), Cylinder(5)]);
        Check.Equal(1, fitter.Best(Shapes.Garment(Shapes.Tube(5.3, 5, 35))).Index, "roupa do corpo fino");
        Check.Equal(0, fitter.Best(Shapes.Garment(Shapes.Tube(6.3, 5, 35))).Index, "roupa do corpo de referência");
        Check.Near(0, fitter.Best(Shapes.Garment(Shapes.Tube(5.3, 5, 35))).Inside, 0, "sem atravessar");
    }

    /// Para mostrar, a folga também conta: o corpo magro nunca atravessa, mas a roupa fica sobrando nele.
    public void ClosestBodyIsTheOneThatFits()
    {
        BodyModel Cylinder(double radius) => Shapes.Body(Shapes.Tube(radius, 0, 40), _ => BodyRegion.Waist);
        var fitter = new BodyFitter([Cylinder(5), Cylinder(6)]);
        var loose = Shapes.Garment(Shapes.Tube(6.2, 5, 35));
        Check.Equal(0, fitter.Best(loose).Index, "o magro não atravessa");
        Check.Equal(1, fitter.Closest(loose), "mas a roupa é do outro");
        Check.Equal(0, fitter.Closest(Shapes.Garment(Shapes.Tube(5.2, 5, 35))), "roupa do magro");
        var withBody = new GarmentModel("roupa", [.. loose.Parts, new(Shapes.Tube(5, 0, 40), SurfaceMaterial.Opaque, PartRole.Skin)]);
        Check.Equal(0, fitter.Closest(withBody), "o corpo que vem na roupa decide");
    }

    public void BrokenSkinningIsRejected()
    {
        Check.Throws<ArgumentException>(() => _ = new SkinBinding(["a"], [0, 0, 0, 1], new float[4]), "osso fora da lista");
        Check.Throws<ArgumentException>(() => CbbeRegions.Label("x", Shapes.Plane(0), new(["a"], new ushort[4], new float[4])), "pesos de outra malha");
        Check.Equal("b", new SkinBinding(["a", "b"], [0, 1, 0, 0], [.4f, .5f, .1f, 0]).Dominant(0), "osso dominante");
    }
}
