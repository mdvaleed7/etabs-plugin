// Build-only stand-in for CSI's ETABSv1 API so the offline checks compile without ETABS.
// Holds only the names this plugin calls. It contains no CSI code and cannot connect to ETABS.
// Never ship it: normal builds use the ETABSv1.dll installed with ETABS.
#nullable disable
namespace ETABSv1;

public class Helper : cHelper
{
    public cOAPI GetObject(string @typeName) => throw new System.NotSupportedException();
    public cOAPI GetObjectProcess(string @typeName, int @pid) => throw new System.NotSupportedException();
}

public interface cAnalysisResults
{
    int AssembledJointMass_1(string @MassSourceName, string @Name, eItemTypeElm @ItemTypeElm, ref int @NumberResults, ref string[] @PointElm, ref string[] @MassSource, ref double[] @U1, ref double[] @U2, ref double[] @U3, ref double[] @R1, ref double[] @R2, ref double[] @R3);
    int BaseReact(ref int @NumberResults, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @FX, ref double[] @FY, ref double[] @FZ, ref double[] @MX, ref double[] @ParamMy, ref double[] @MZ, ref double @GX, ref double @GY, ref double @GZ);
    int FrameForce(string @Name, eItemTypeElm @ItemTypeElm, ref int @NumberResults, ref string[] @Obj, ref double[] @ObjSta, ref string[] @Elm, ref double[] @ElmSta, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @P, ref double[] @V2, ref double[] @V3, ref double[] @T, ref double[] @M2, ref double[] @M3);
    int JointDispl(string @Name, eItemTypeElm @ItemTypeElm, ref int @NumberResults, ref string[] @Obj, ref string[] @Elm, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @U1, ref double[] @U2, ref double[] @U3, ref double[] @R1, ref double[] @R2, ref double[] @R3);
    int JointDrifts(ref int @NumberResults, ref string[] @Story, ref string[] @Label, ref string[] @Name, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @DisplacementX, ref double[] @DisplacementY, ref double[] @DriftX, ref double[] @DriftY);
    int JointReact(string @Name, eItemTypeElm @ItemTypeElm, ref int @NumberResults, ref string[] @Obj, ref string[] @Elm, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @F1, ref double[] @F2, ref double[] @F3, ref double[] @M1, ref double[] @M2, ref double[] @M3);
    int ModalParticipatingMassRatios(ref int @NumberResults, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @Period, ref double[] @UX, ref double[] @UY, ref double[] @UZ, ref double[] @SumUX, ref double[] @SumUY, ref double[] @SumUZ, ref double[] @RX, ref double[] @RY, ref double[] @RZ, ref double[] @SumRX, ref double[] @SumRY, ref double[] @SumRZ);
    int ModalParticipationFactors(ref int @NumberResults, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @Period, ref double[] @UX, ref double[] @UY, ref double[] @UZ, ref double[] @RX, ref double[] @RY, ref double[] @RZ, ref double[] @ModalMass, ref double[] @ModalStiff);
    int ModalPeriod(ref int @NumberResults, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @Period, ref double[] @Frequency, ref double[] @CircFreq, ref double[] @EigenValue);
    int ModeShape(string @Name, eItemTypeElm @ItemTypeElm, ref int @NumberResults, ref string[] @Obj, ref string[] @Elm, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref double[] @U1, ref double[] @U2, ref double[] @U3, ref double[] @R1, ref double[] @R2, ref double[] @R3);
    int PierForce(ref int @NumberResults, ref string[] @StoryName, ref string[] @PierName, ref string[] @LoadCase, ref string[] @Location, ref double[] @P, ref double[] @V2, ref double[] @V3, ref double[] @T, ref double[] @M2, ref double[] @M3);
    int SpandrelForce(ref int @NumberResults, ref string[] @StoryName, ref string[] @SpandrelName, ref string[] @LoadCase, ref string[] @Location, ref double[] @P, ref double[] @V2, ref double[] @V3, ref double[] @T, ref double[] @M2, ref double[] @M3);
    int StoryDrifts(ref int @NumberResults, ref string[] @Story, ref string[] @LoadCase, ref string[] @StepType, ref double[] @StepNum, ref string[] @Direction, ref double[] @Drift, ref string[] @Label, ref double[] @X, ref double[] @Y, ref double[] @Z);
    cAnalysisResultsSetup Setup { get; }
}

public interface cAnalysisResultsSetup
{
    int DeselectAllCasesAndCombosForOutput();
    int GetCaseSelectedForOutput(string @Name, ref bool @Selected);
    int GetComboSelectedForOutput(string @Name, ref bool @Selected);
    int GetOptionNLStatic(ref int @Value);
    int SetCaseSelectedForOutput(string @Name, bool @Selected = true);
    int SetComboSelectedForOutput(string @Name, bool @Selected = true);
    int SetOptionMultiStepStatic(int @Value);
    int SetOptionNLStatic(int @Value);
}

public interface cAnalyze
{
    int GetCaseStatus(ref int @NumberItems, ref string[] @CaseName, ref int[] @Status);
    int GetRunCaseFlag(ref int @NumberItems, ref string[] @CaseName, ref bool[] @Run);
    int GetSolverOption_3(ref int @SolverType, ref int @SolverProcessType, ref int @NumberParallelRuns, ref int @ResponseFileSizeMaxMB, ref int @NumberAnalysisThreads, ref string @StiffCase);
    int ModifyUndeformedGeometry(string @CaseName, double @SF, int @Stage = -1, bool @Original = false);
    int RunAnalysis();
    int SetRunCaseFlag(string @Name, bool @Run, bool @All = false);
    int SetSolverOption_3(int @SolverType, int @SolverProcessType, int @NumberParallelRuns, int @ResponseFileSizeMaxMB, int @NumberAnalysisThreads, string @StiffCase = "");
}

public interface cAreaElm
{
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetObj(string @Name, ref string @Obj);
    int GetPoints(string @Name, ref int @NumberPoints, ref string[] @Point);
    int GetProperty(string @Name, ref string @PropName);
}

public interface cAreaObj
{
    int AddByCoord(int @NumberPoints, ref double[] @X, ref double[] @Y, ref double[] @Z, ref string @Name, string @PropName = "Default", string @UserName = "", string @CSys = "Global");
    int AddByPoint(int @NumberPoints, ref string[] @Point, ref string @Name, string @PropName = "Default", string @UserName = "");
    int Count();
    int GetAllAreas(ref int @NumberNames, ref string[] @MyName, ref eAreaDesignOrientation[] @DesignOrientation, ref int @NumberBoundaryPts, ref int[] @PointDelimiter, ref string[] @PointNames, ref double[] @PointX, ref double[] @PointY, ref double[] @PointZ);
    int GetDesignOrientation(string @Name, ref eAreaDesignOrientation @DesignOrientation);
    int GetDiaphragm(string @Name, ref string @DiaphragmName);
    int GetElm(string @Name, ref int @NElm, ref string[] @Elm);
    int GetLabelFromName(string @Name, ref string @Label, ref string @Story);
    int GetLabelNameList(ref int @NumberNames, ref string[] @MyName, ref string[] @MyLabel, ref string[] @MyStory);
    int GetLoadUniform(string @Name, ref int @NumberItems, ref string[] @AreaName, ref string[] @LoadPat, ref string[] @CSys, ref int[] @Dir, ref double[] @Value, eItemType @ItemType = (eItemType)0);
    int GetLocalAxes(string @Name, ref double @Ang, ref bool @Advanced);
    int GetMaterialOverwrite(string @Name, ref string @PropName);
    int GetModifiers(string @Name, ref double[] @Value);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetNameListOnStory(string @StoryName, ref int @NumberNames, ref string[] @MyName);
    int GetOpening(string @Name, ref bool @IsOpening);
    int GetPier(string @Name, ref string @PierName);
    int GetPoints(string @Name, ref int @NumberPoints, ref string[] @Point);
    int GetProperty(string @Name, ref string @PropName);
    int GetSelected(string @Name, ref bool @Selected);
    int SetDiaphragm(string @Name, string @DiaphragmName);
    int SetGroupAssign(string @Name, string @GroupName, bool @Remove = false, eItemType @ItemType = (eItemType)0);
    int SetLoadUniform(string @Name, string @LoadPat, double @Value, int @Dir, bool @Replace = true, string @CSys = "Global", eItemType @ItemType = (eItemType)0);
    int SetOpening(string @Name, bool @IsOpening, eItemType @ItemType = (eItemType)0);
    int SetMaterialOverwrite(string @Name, string @PropName, eItemType @ItemType = (eItemType)0);
    int SetModifiers(string @Name, ref double[] @Value, eItemType @ItemType = (eItemType)0);
    int SetPier(string @Name, string @PierName, eItemType @ItemType = (eItemType)0);
    int SetProperty(string @Name, string @PropName, eItemType @ItemType = (eItemType)0);
    int SetSelected(string @Name, bool @Selected, eItemType @ItemType = (eItemType)0);
    int SetSpandrel(string @Name, string @SpandrelName, eItemType @ItemType = (eItemType)0);
}

public interface cCaseModalEigen
{
    int GetInitialCase(string @Name, ref string @InitialCase);
    int GetLoads(string @Name, ref int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref double[] @TargetPar, ref bool[] @StaticCorrect);
    int GetNumberModes(string @Name, ref int @MaxModes, ref int @MinModes);
    int GetParameters(string @Name, ref double @EigenShiftFreq, ref double @EigenCutOff, ref double @EigenTol, ref int @AllowAutoFreqShift);
    int SetCase(string @Name);
    int SetInitialCase(string @Name, string @InitialCase);
    int SetLoads(string @Name, int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref double[] @TargetPar, ref bool[] @StaticCorrect);
    int SetNumberModes(string @Name, int @MaxModes, int @MinModes);
    int SetParameters(string @Name, double @EigenShiftFreq, double @EigenCutOff, double @EigenTol, int @AllowAutoFreqShift);
}

public interface cCaseModalRitz
{
    int GetInitialCase(string @Name, ref string @InitialCase);
    int GetLoads(string @Name, ref int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref int[] @RitzMaxCyc, ref double[] @TargetPar);
    int GetNumberModes(string @Name, ref int @MaxModes, ref int @MinModes);
    int SetCase(string @Name);
    int SetInitialCase(string @Name, string @InitialCase);
    int SetLoads(string @Name, int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref int[] @RitzMaxCyc, ref double[] @TargetPar);
    int SetNumberModes(string @Name, int @MaxModes, int @MinModes);
}

public interface cCaseResponseSpectrum
{
    int GetDampConstant(string @Name, ref double @Damp);
    int GetDampType(string @Name, ref int @DampType);
    int GetDirComb(string @Name, ref int @MyType, ref double @SF);
    int GetEccentricity(string @Name, ref double @Eccen);
    int GetLoads(string @Name, ref int @NumberLoads, ref string[] @LoadName, ref string[] @Func, ref double[] @SF, ref string[] @CSys, ref double[] @Ang);
    int GetModalCase(string @Name, ref string @ModalCase);
    int GetModalComb_1(string @Name, ref int @MyType, ref double @F1, ref double @F2, ref int @PeriodicRigidCombType, ref double @Td);
    int SetCase(string @Name);
    int SetEccentricity(string @Name, double @Eccen);
    int SetLoads(string @Name, int @NumberLoads, ref string[] @LoadName, ref string[] @Func, ref double[] @SF, ref string[] @CSys, ref double[] @Ang);
    int SetModalCase(string @Name, string @ModalCase);
}

public interface cCaseStaticLinear
{
    int GetLoads(string @Name, ref int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref double[] @SF);
    int SetCase(string @Name);
    int SetLoads(string @Name, int @NumberLoads, ref string[] @LoadType, ref string[] @LoadName, ref double[] @SF);
}

public interface cCaseStaticNonlinearStaged
{
    int GetGeometricNonlinearity(string @Name, ref int @NLGeomType);
    int GetHingeUnloading(string @Name, ref int @UnloadType);
    int GetInitialCase(string @Name, ref string @InitialCase);
    int GetMassSource(string @Name, ref string @mSource);
    int GetMaterialNonlinearity(string @Name, ref bool @TimeDepMatProp);
    int GetResultsSaved(string @Name, ref int @StagedSaveOption, ref int @StagedMinSteps, ref int @StagedMinStepsTD);
    int GetSolControlParameters(string @Name, ref int @MaxTotalSteps, ref int @MaxFailedSubSteps, ref int @MaxIterCS, ref int @MaxIterNR, ref double @TolConvD, ref bool @UseEventStepping, ref double @TolEventD, ref int @MaxLineSearchPerIter, ref double @TolLineSearch, ref double @LineSearchStepFact);
    int GetStageData_2(string @Name, ref int @Stage, ref int @NumberOperations, ref int[] @Operation, ref string[] @ObjectType, ref string[] @ObjectName, ref double[] @Age, ref string[] @MyType, ref string[] @MyName, ref double[] @SF);
    int GetStageDefinitions_2(string @Name, ref int @NumberStages, ref double[] @Duration, ref bool[] @Output, ref string[] @OutputName, ref string[] @Comment);
    int GetTargetForceParameters(string @Name, ref double @TolConvF, ref int @MaxIter, ref double @AccelFact, ref bool @NoStop);
    int SetCase(string @Name);
    int SetGeometricNonlinearity(string @Name, int @NLGeomType);
    int SetMaterialNonlinearity(string @Name, bool @TimeDepMatProp);
    int SetResultsSaved(string @Name, int @StagedSaveOption, int @StagedMinSteps = 1, int @StagedMinStepsTD = 1);
    int SetStageData_2(string @Name, int @Stage, int @NumberOperations, ref int[] @Operation, ref string[] @ObjectType, ref string[] @ObjectName, ref double[] @Age, ref string[] @MyType, ref string[] @MyName, ref double[] @SF);
    int SetStageDefinitions_2(string @Name, int @NumberStages, ref double[] @Duration, ref bool[] @Output, ref string[] @OutputName, ref string[] @Comment);
}

public interface cCombo
{
    int Add(string @Name, int @ComboType);
    int Delete(string @Name);
    int DeleteCase(string @Name, eCNameType @CNameType, string @CName);
    int GetCaseList(string @Name, ref int @NumberItems, ref eCNameType[] @CNameType, ref string[] @CName, ref double[] @SF);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetTypeCombo(string @Name, ref int @ComboType);
    int GetTypeOAPI(string @name, ref int @ComboType);
    int SetCaseList(string @Name, ref eCNameType @CNameType, string @CName, double @SF);
}

public interface cDCoIndian_IS_456_2000
{
    int SetOverwrite(string @Name, int @Item, double @Value, eItemType @ItemType = (eItemType)0);
}

public interface cDatabaseTables
{
    int ApplyEditedTables(bool @FillImportLog, ref int @NumFatalErrors, ref int @NumErrorMsgs, ref int @NumWarnMsgs, ref int @NumInfoMsgs, ref string @ImportLog);
    int CancelTableEditing();
    int GetAllFieldsInTable(string @TableKey, ref int @TableVersion, ref int @NumberFields, ref string[] @FieldKey, ref string[] @FieldName, ref string[] @Description, ref string[] @UnitsString, ref bool[] @IsImportable);
    int GetAllTables(ref int @NumberTables, ref string[] @TableKey, ref string[] @TableName, ref int[] @ImportType, ref bool[] @IsEmpty);
    int GetAvailableTables(ref int @NumberTables, ref string[] @TableKey, ref string[] @TableName, ref int[] @ImportType);
    int GetLoadCasesSelectedForDisplay(ref int @NumberSelectedLoadCases, ref string[] @LoadCaseList);
    int GetLoadCombinationsSelectedForDisplay(ref int @NumberSelectedLoadCombinations, ref string[] @LoadCombinationList);
    int GetTableForDisplayArray(string @TableKey, ref string[] @FieldKeyList, string @GroupName, ref int @TableVersion, ref string[] @FieldsKeysIncluded, ref int @NumberRecords, ref string[] @TableData);
    int GetTableForEditingArray(string @TableKey, string @GroupName, ref int @TableVersion, ref string[] @FieldsKeysIncluded, ref int @NumberRecords, ref string[] @TableData);
    int SetLoadCasesSelectedForDisplay(ref string[] @LoadCaseList);
    int SetLoadCombinationsSelectedForDisplay(ref string[] @LoadCombinationList);
    int SetTableForEditingArray(string @TableKey, ref int @TableVersion, ref string[] @FieldsKeysIncluded, int @NumberRecords, ref string[] @TableData);
}

public interface cDesignConcrete
{
    int GetCode(ref string @CodeName);
    bool GetResultsAvailable();
    int GetSummaryResultsBeam(string @Name, ref int @NumberItems, ref string[] @FrameName, ref double[] @Location, ref string[] @TopCombo, ref double[] @TopArea, ref string[] @BotCombo, ref double[] @BotArea, ref string[] @VMajorCombo, ref double[] @VMajorArea, ref string[] @TLCombo, ref double[] @TLArea, ref string[] @TTCombo, ref double[] @TTArea, ref string[] @ErrorSummary, ref string[] @WarningSummary, eItemType @ItemType = (eItemType)0);
    int GetSummaryResultsJoint(string @Name, ref int @NumberItems, ref string[] @FrameName, ref string[] @LCJSRatioMajor, ref double[] @JSRatioMajor, ref string[] @LCJSRatioMinor, ref double[] @JSRatioMinor, ref string[] @LCBCCRatioMajor, ref double[] @BCCRatioMajor, ref string[] @LCBCCRatioMinor, ref double[] @BCCRatioMinor, ref string[] @ErrorSummary, ref string[] @WarningSummary, eItemType @ItemType = (eItemType)0);
    int SetCode(string @CodeName);
    int SetComboStrength(string @Name, bool @Selected);
    int StartDesign();
    cDCoIndian_IS_456_2000 Indian_IS_456_2000 { get; }
}

public interface cDesignConcreteSlab
{
    int GetFlexureAndShear(ref string[] @StoryName, ref string[] @DesignStripName, ref double[] @Station, ref double[] @ConcWidth, ref string[] @FTopCombo, ref double[] @FTopMoment, ref double[] @FTopArea, ref double[] @FTopAMin, ref string[] @FBotCombo, ref double[] @FBotMoment, ref double[] @FBotArea, ref double[] @FBotAMin, ref double[] @AxialForce, ref string[] @VCombo, ref double[] @VForce, ref double[] @VArea, ref string[] @Status, ref double[] @GlobalX, ref double[] @GlobalY, ref string[] @Layer);
    cDesignStrip DesignStrip { get; }
}

public interface cDesignStrip
{
    int GetDesignStrip_1(string @Name, ref int @DesignType, ref string[] @Point, ref double[] @GlobalX, ref double[] @GlobalY, ref double[] @GlobalZ, ref double[] @WBLeft, ref double[] @WBRight, ref double[] @WALeft, ref double[] @WARight, ref bool[] @AutoWiden);
    int GetGUID(string @Name, ref string @GUID);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
}

public interface cDiaphragm
{
    int GetDiaphragm(string @Name, ref bool @SemiRigid);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int SetDiaphragm(string @Name, bool @SemiRigid);
}

public interface cFile
{
    int NewBlank();
    int NewGridOnly(int @NumberStorys, double @TypicalStoryHeight, double @BottomStoryHeight, int @NumberLinesX, int @NumberLinesY, double @SpacingX, double @SpacingY);
    int OpenFile(string @FileName);
    int Save(string @FileName = "");
}

public interface cFrameObj
{
    int AddByCoord(double @XI, double @YI, double @ZI, double @XJ, double @YJ, double @ZJ, ref string @Name, string @PropName = "Default", string @UserName = "", string @CSys = "Global");
    int AddByPoint(string @Point1, string @Point2, ref string @Name, string @PropName = "Default", string @UserName = "");
    int Count(string @MyType = "All");
    int GetAllFrames(ref int @NumberNames, ref string[] @MyName, ref string[] @PropName, ref string[] @StoryName, ref string[] @PointName1, ref string[] @PointName2, ref double[] @Point1X, ref double[] @Point1Y, ref double[] @Point1Z, ref double[] @Point2X, ref double[] @Point2Y, ref double[] @Point2Z, ref double[] @Angle, ref double[] @Offset1X, ref double[] @Offset2X, ref double[] @Offset1Y, ref double[] @Offset2Y, ref double[] @Offset1Z, ref double[] @Offset2Z, ref int[] @CardinalPoint, string @csys = "Global");
    int GetDesignOrientation(string @Name, ref eFrameDesignOrientation @DesignOrientation);
    int GetEndLengthOffset(string @Name, ref bool @AutoOffset, ref double @Length1, ref double @Length2, ref double @RZ);
    int GetGroupAssign(string @Name, ref int @NumberGroups, ref string[] @Groups);
    int GetLabelFromName(string @Name, ref string @Label, ref string @Story);
    int GetLabelNameList(ref int @NumberNames, ref string[] @MyName, ref string[] @MyLabel, ref string[] @MyStory);
    int GetLoadDistributed(string @Name, ref int @NumberItems, ref string[] @FrameName, ref string[] @LoadPat, ref int[] @MyType, ref string[] @CSys, ref int[] @Dir, ref double[] @RD1, ref double[] @RD2, ref double[] @Dist1, ref double[] @Dist2, ref double[] @Val1, ref double[] @Val2, eItemType @ItemType = (eItemType)0);
    int GetLoadPoint(string @Name, ref int @NumberItems, ref string[] @FrameName, ref string[] @LoadPat, ref int[] @MyType, ref string[] @CSys, ref int[] @Dir, ref double[] @RelDist, ref double[] @Dist, ref double[] @Val, eItemType @ItemType = (eItemType)0);
    int GetLocalAxes(string @Name, ref double @Ang, ref bool @Advanced);
    int GetMaterialOverwrite(string @Name, ref string @PropName);
    int GetModifiers(string @Name, ref double[] @Value);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetNameListOnStory(string @StoryName, ref int @NumberNames, ref string[] @MyName);
    int GetPier(string @Name, ref string @PierName);
    int GetPoints(string @Name, ref string @Point1, ref string @Point2);
    int GetReleases(string @Name, ref bool[] @II, ref bool[] @JJ, ref double[] @StartValue, ref double[] @EndValue);
    int GetSection(string @Name, ref string @PropName, ref string @SAuto);
    int GetSectionNonPrismatic(string @Name, ref string @PropName, ref double @SVarTotalLength, ref double @SVarRelStartLoc);
    int GetSelected(string @Name, ref bool @Selected);
    int GetTransformationMatrix(string @Name, ref double[] @Value, bool @IsGlobal = true);
    int SetGroupAssign(string @Name, string @GroupName, bool @Remove = false, eItemType @ItemType = (eItemType)0);
    int SetLoadDistributed(string @Name, string @LoadPat, int @MyType, int @Dir, double @Dist1, double @Dist2, double @Val1, double @Val2, string @CSys = "Global", bool @RelDist = true, bool @Replace = true, eItemType @ItemType = (eItemType)0);
    int SetLoadPoint(string @Name, string @LoadPat, int @MyType, int @Dir, double @Dist, double @Val, string @CSys = "Global", bool @RelDist = true, bool @Replace = true, eItemType @ItemType = (eItemType)0);
    int SetLocalAxes(string @Name, double @Ang, eItemType @ItemType = (eItemType)0);
    int SetModifiers(string @Name, ref double[] @Value, eItemType @ItemType = (eItemType)0);
    int SetReleases(string @Name, ref bool[] @II, ref bool[] @JJ, ref double[] @StartValue, ref double[] @EndValue, eItemType @ItemType = (eItemType)0);
    int SetSection(string @Name, string @PropName, eItemType @ItemType = (eItemType)0, double @SVarRelStartLoc = 0, double @SVarTotalLength = 0);
    int SetSelected(string @Name, bool @Selected, eItemType @ItemType = (eItemType)0);
}

public interface cFunction
{
    int GetNameList(ref int @NumberNames, ref string[] @MyName, int @FuncType = 0);
    int GetTypeOAPI(string @Name, ref int @FuncType, ref int @AddType);
    int GetValues(string @Name, ref int @NumberItems, ref double[] @MyTime, ref double[] @Value);
}

public interface cGroup
{
    int GetAssignments(string @Name, ref int @NumberItems, ref int[] @ObjectType, ref string[] @ObjectName);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int SetGroup(string @Name, int @Color = -1, bool @SpecifiedForSelection = true, bool @SpecifiedForSectionCutDefinition = true, bool @SpecifiedForSteelDesign = true, bool @SpecifiedForConcreteDesign = true, bool @SpecifiedForAluminumDesign = true, bool @SpecifiedForColdFormedDesign = true, bool @SpecifiedForStaticNLActiveStage = true, bool @SpecifiedForBridgeResponseOutput = true, bool @SpecifiedForAutoSeismicOutput = false, bool @SpecifiedForAutoWindOutput = false, bool @SpecifiedForMassAndWeight = true);
}

public interface cHelper
{
    cOAPI GetObject(string @typeName);
    cOAPI GetObjectProcess(string @typeName, int @pid);
}

public interface cLinkObj
{
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int SetSelected(string @Name, bool @Selected, eItemType @ItemType = (eItemType)0);
}

public interface cLoadCases
{
    int Delete(string @Name);
    int GetNameList(ref int @NumberNames, ref string[] @MyName, eLoadCaseType @CaseType = (eLoadCaseType)0);
    int GetTypeOAPI(string @Name, ref eLoadCaseType @CaseType, ref int @SubType);
    int GetTypeOAPI_1(string @Name, ref eLoadCaseType @CaseType, ref int @SubType, ref eLoadPatternType @DesignType, ref int @DesignTypeOption, ref int @Auto);
    cCaseModalEigen ModalEigen { get; }
    cCaseModalRitz ModalRitz { get; }
    cCaseResponseSpectrum ResponseSpectrum { get; }
    cCaseStaticLinear StaticLinear { get; }
    cCaseStaticNonlinearStaged StaticNonlinearStaged { get; }
}

public interface cLoadPatterns
{
    int Add(string @Name, eLoadPatternType @MyType, double @SelfWTMultiplier = 0, bool @AddAnalysisCase = true);
    int GetAutoSeismicCode(string @Name, ref string @CodeName);
    int GetAutoWindCode(string @Name, ref string @CodeName);
    int GetLoadType(string @Name, ref eLoadPatternType @MyType);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetSelfWTMultiplier(string @Name, ref double @SelfWTMultiplier);
    int SetSelfWTMultiplier(string @Name, double @SelfWTMultiplier);
}

public interface cOAPI
{
    int ApplicationExit(bool @FileSave);
    int Hide();
    cSapModel SapModel { get; }
}

public interface cPierLabel
{
    int GetPier(string @Name);
    int SetPier(string @Name);
}

public interface cPluginCallback
{
    void Finish(int @iVal);
}

public interface cPluginContract
{
}

public interface cPointElm
{
    int GetCoordCartesian(string @Name, ref double @X, ref double @Y, ref double @Z, string @CSys = "Global");
    int GetObj(string @Name, ref string @Obj, ref int @ObjType);
    int GetTransformationMatrix(string @Name, ref double[] @Value);
}

public interface cPointObj
{
    int AddCartesian(double @X, double @Y, double @Z, ref string @Name, string @UserName = "", string @CSys = "Global", bool @MergeOff = false, int @MergeNumber = 0);
    int Count();
    int GetAllPoints(ref int @NumberNames, ref string[] @MyName, ref double[] @X, ref double[] @Y, ref double[] @Z, string @csys = "Global");
    int GetConnectivity(string @Name, ref int @NumberItems, ref int[] @ObjectType, ref string[] @ObjectName, ref int[] @PointNumber);
    int GetCoordCartesian(string @Name, ref double @X, ref double @Y, ref double @Z, string @CSys = "Global");
    int GetDiaphragm(string @Name, ref eDiaphragmOption @DiaphragmOption, ref string @DiaphragmName);
    int GetLabelFromName(string @Name, ref string @Label, ref string @Story);
    int GetLoadForce(string @Name, ref int @NumberItems, ref string[] @PointName, ref string[] @LoadPat, ref int[] @LcStep, ref string[] @CSys, ref double[] @F1, ref double[] @F2, ref double[] @F3, ref double[] @M1, ref double[] @M2, ref double[] @M3, eItemType @ItemType = (eItemType)0);
    int GetLocalAxes(string @Name, ref double @A, ref double @B, ref double @C, ref bool @Advanced);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetNameListOnStory(string @StoryName, ref int @NumberNames, ref string[] @MyName);
    int GetRestraint(string @Name, ref bool[] @Value);
    int GetTransformationMatrix(string @Name, ref double[] @Value, bool @IsGlobal = true);
    int SetGroupAssign(string @Name, string @GroupName, bool @Remove = false, eItemType @ItemType = (eItemType)0);
    int SetLoadForce(string @Name, string @LoadPat, ref double[] @Value, bool @Replace = false, string @CSys = "Global", eItemType @ItemType = (eItemType)0);
    int SetRestraint(string @Name, ref bool[] @Value, eItemType @ItemType = (eItemType)0);
    int SetSelected(string @Name, bool @Selected, eItemType @ItemType = (eItemType)0);
}

public interface cPropArea
{
    int GetDeck(string @Name, ref eDeckType @DeckType, ref eShellType @ShellType, ref string @MatProp, ref double @Thickness, ref int @color, ref string @notes, ref string @GUID);
    int GetModifiers(string @Name, ref double[] @Value);
    int GetNameList(ref int @NumberNames, ref string[] @MyName, int @PropType = 0);
    int GetSlab(string @Name, ref eSlabType @SlabType, ref eShellType @ShellType, ref string @MatProp, ref double @Thickness, ref int @color, ref string @notes, ref string @GUID);
    int GetWall(string @Name, ref eWallPropType @WallPropType, ref eShellType @ShellType, ref string @MatProp, ref double @Thickness, ref int @color, ref string @notes, ref string @GUID);
    int SetModifiers(string @Name, ref double[] @Value);
    int SetSlab(string @Name, eSlabType @SlabType, eShellType @ShellType, string @MatProp, double @Thickness, int @color = -1, string @notes = "", string @GUID = "");
    int SetWall(string @Name, eWallPropType @WallPropType, eShellType @ShellType, string @MatProp, double @Thickness, int @color = -1, string @notes = "", string @GUID = "");
}

public interface cPropFrame
{
    int GetCircle(string @Name, ref string @FileName, ref string @MatProp, ref double @T3, ref int @Color, ref string @Notes, ref string @GUID);
    int GetISection_1(string @Name, ref string @FileName, ref string @MatProp, ref double @T3, ref double @T2, ref double @Tf, ref double @Tw, ref double @T2b, ref double @Tfb, ref double @FilletRadius, ref int @Color, ref string @Notes, ref string @GUID);
    int GetMaterial(string @Name, ref string @MatProp);
    int GetModifiers(string @Name, ref double[] @Value);
    int GetNameInPropFile(string @Name, ref string @NameInFile, ref string @FileName, ref string @MatProp, ref eFramePropType @PropType);
    int GetNameList(ref int @NumberNames, ref string[] @MyName, eFramePropType @PropType = (eFramePropType)0);
    int GetNonPrismatic(string @Name, ref int @NumberItems, ref string[] @StartSec, ref string[] @EndSec, ref double[] @MyLength, ref int[] @MyType, ref int[] @EI33, ref int[] @EI22, ref int @Color, ref string @Notes, ref string @GUID);
    int GetRebarBeam(string @Name, ref string @MatPropLong, ref string @MatPropConfine, ref double @CoverTop, ref double @CoverBot, ref double @TopLeftArea, ref double @TopRightArea, ref double @BotLeftArea, ref double @BotRightArea);
    int GetRebarColumn(string @Name, ref string @MatPropLong, ref string @MatPropConfine, ref int @Pattern, ref int @ConfineType, ref double @Cover, ref int @NumberCBars, ref int @NumberR3Bars, ref int @NumberR2Bars, ref string @RebarSize, ref string @TieSize, ref double @TieSpacingLongit, ref int @Number2DirTieBars, ref int @Number3DirTieBars, ref bool @ToBeDesigned);
    int GetRectangle(string @Name, ref string @FileName, ref string @MatProp, ref double @T3, ref double @T2, ref int @Color, ref string @Notes, ref string @GUID);
    int GetTypeOAPI(string @Name, ref eFramePropType @PropType);
    int ImportProp(string @Name, string @MatProp, string @FileName, string @PropName, int @Color = -1, string @Notes = "", string @GUID = "");
    int SetCircle(string @Name, string @MatProp, double @T3, int @Color = -1, string @Notes = "", string @GUID = "");
    int SetISection(string @Name, string @MatProp, double @T3, double @T2, double @Tf, double @Tw, double @T2b, double @Tfb, int @Color = -1, string @Notes = "", string @GUID = "");
    int SetModifiers(string @Name, ref double[] @Value);
    int SetNonPrismatic(string @Name, int @NumberItems, ref string[] @StartSec, ref string[] @EndSec, ref double[] @MyLength, ref int[] @MyType, ref int[] @EI33, ref int[] @EI22, int @Color = -1, string @Notes = "", string @GUID = "");
    int SetRebarBeam(string @Name, string @MatPropLong, string @MatPropConfine, double @CoverTop, double @CoverBot, double @TopLeftArea, double @TopRightArea, double @BotLeftArea, double @BotRightArea);
    int SetRebarColumn(string @Name, string @MatPropLong, string @MatPropConfine, int @Pattern, int @ConfineType, double @Cover, int @NumberCBars, int @NumberR3Bars, int @NumberR2Bars, string @RebarSize, string @TieSize, double @TieSpacingLongit, int @Number2DirTieBars, int @Number3DirTieBars, bool @ToBeDesigned);
    int SetRectangle(string @Name, string @MatProp, double @T3, double @T2, int @Color = -1, string @Notes = "", string @GUID = "");
}

public interface cPropMaterial
{
    int GetMPIsotropic(string @Name, ref double @E, ref double @U, ref double @A, ref double @G, double @Temp = 0);
    int GetMassSource_1(ref bool @IncludeElements, ref bool @IncludeAddedMass, ref bool @IncludeLoads, ref int @NumberLoads, ref string[] @LoadPat, ref double[] @sf);
    int GetNameList(ref int @NumberNames, ref string[] @MyName, eMatType @MatType = (eMatType)0);
    int GetOConcrete_1(string @Name, ref double @Fc, ref bool @IsLightweight, ref double @FcsFactor, ref int @SSType, ref int @SSHysType, ref double @StrainAtFc, ref double @StrainUltimate, ref double @FinalSlope, ref double @FrictionAngle, ref double @DilatationalAngle, double @Temp = 0);
    int GetORebar_1(string @Name, ref double @Fy, ref double @Fu, ref double @EFy, ref double @EFu, ref int @SSType, ref int @SSHysType, ref double @StrainAtHardening, ref double @StrainUltimate, ref double @FinalSlope, ref bool @UseCaltransSSDefaults, double @Temp = 0);
    int GetOSteel_1(string @Name, ref double @Fy, ref double @Fu, ref double @EFy, ref double @EFu, ref int @SSType, ref int @SSHysType, ref double @StrainAtHardening, ref double @StrainAtMaxStress, ref double @StrainAtRupture, ref double @FinalSlope, double @Temp = 0);
    int GetTypeOAPI(string @Name, ref eMatType @MatType, ref int @SymType);
    int GetWeightAndMass(string @Name, ref double @W, ref double @M, double @Temp = 0);
    int SetMPIsotropic(string @Name, double @E, double @U, double @A, double @Temp = 0);
    int SetMassSource_1(ref bool @IncludeElements, ref bool @IncludeAddedMass, ref bool @IncludeLoads, int @NumberLoads, ref string[] @LoadPat, ref double[] @sf);
    int SetMaterial(string @Name, eMatType @MatType, int @Color = -1, string @Notes = "", string @GUID = "");
    int SetOConcrete_1(string @Name, double @Fc, bool @IsLightweight, double @FcsFactor, int @SSType, int @SSHysType, double @StrainAtFc, double @StrainUltimate, double @FinalSlope, double @FrictionAngle = 0, double @DilatationalAngle = 0, double @Temp = 0);
    int SetORebar_1(string @Name, double @Fy, double @Fu, double @EFy, double @EFu, int @SSType, int @SSHysType, double @StrainAtHardening, double @StrainUltimate, double @FinalSlope, bool @UseCaltransSSDefaults, double @Temp = 0);
    int SetOSteel_1(string @Name, double @Fy, double @Fu, double @EFy, double @EFu, int @SSType, int @SSHysType, double @StrainAtHardening, double @StrainAtMaxStress, double @StrainAtRupture, double @FinalSlope, double @Temp = 0);
    int SetWeightAndMass(string @Name, int @MyOption, double @Value, double @Temp = 0);
}

public interface cSapModel
{
    int GetMergeTol(ref double @MergeTol);
    string GetModelFilename(bool @IncludePath = true);
    bool GetModelIsLocked();
    eUnits GetPresentUnits();
    int GetVersion(ref string @Version, ref double @MyVersionNumber);
    int InitializeNewModel(eUnits @Units = (eUnits)3);
    int SetMergeTol(double @MergeTol);
    int SetModelIsLocked(bool @Lockit);
    int SetPresentUnits(eUnits @Units);
    cAnalyze Analyze { get; }
    cAreaElm AreaElm { get; }
    cAreaObj AreaObj { get; }
    cDatabaseTables DatabaseTables { get; }
    cDesignConcrete DesignConcrete { get; }
    cDesignConcreteSlab DesignConcreteSlab { get; }
    cDiaphragm Diaphragm { get; }
    cFile File { get; }
    cFrameObj FrameObj { get; }
    cFunction Func { get; }
    cGroup GroupDef { get; }
    cLinkObj LinkObj { get; }
    cLoadCases LoadCases { get; }
    cLoadPatterns LoadPatterns { get; }
    cPierLabel PierLabel { get; }
    cPointElm PointElm { get; }
    cPointObj PointObj { get; }
    cPropArea PropArea { get; }
    cPropFrame PropFrame { get; }
    cPropMaterial PropMaterial { get; }
    cCombo RespCombo { get; }
    cAnalysisResults Results { get; }
    cSelect SelectObj { get; }
    cSpandrelLabel SpandrelLabel { get; }
    cStory Story { get; }
    cView View { get; }
}

public interface cSelect
{
    int ClearSelection();
    int GetSelected(ref int @NumberItems, ref int[] @ObjectType, ref string[] @ObjectName);
}

public interface cSpandrelLabel
{
    int GetNameList(ref int @NumberNames, ref string[] @MyName, ref bool[] @IsMultiStory);
    int GetSectionProperties(string @Name, ref int @NumberStories, ref string[] @StoryName, ref int[] @NumAreaObj, ref int[] @NumLineObj, ref double[] @Length, ref double[] @DepthLeft, ref double[] @ThickLeft, ref double[] @DepthRight, ref double[] @ThickRight, ref string[] @MatProp, ref double[] @CGLeftX, ref double[] @CGLeftY, ref double[] @CGLeftZ, ref double[] @CGRightX, ref double[] @CGRightY, ref double[] @CGRightZ);
    int SetSpandrel(string @Name, bool @IsMultiStory);
}

public interface cStory
{
    int GetElevation(string @Name, ref double @Elevation);
    int GetHeight(string @Name, ref double @Height);
    int GetNameList(ref int @NumberNames, ref string[] @MyName);
    int GetStories_2(ref double @BaseElevation, ref int @NumberStories, ref string[] @StoryNames, ref double[] @StoryElevations, ref double[] @StoryHeights, ref bool[] @IsMasterStory, ref string[] @SimilarToStory, ref bool[] @SpliceAbove, ref double[] @SpliceHeight, ref int[] @color);
    int SetHeight(string @Name, double @Height);
    int SetStories_2(double @BaseElevation, int @NumberStories, ref string[] @StoryNames, ref double[] @StoryHeights, ref bool[] @IsMasterStory, ref string[] @SimilarToStory, ref bool[] @SpliceAbove, ref double[] @SpliceHeight, ref int[] @color);
}

public interface cView
{
    int RefreshView(int @Window = 0, bool @Zoom = true);
}

public enum eAreaDesignOrientation { Wall = 1, Floor = 2, Ramp_DO_NOT_USE = 3, Null = 4, Other = 5 }

public enum eCNameType { LoadCase = 0, LoadCombo = 1 }

public enum eDeckType { Filled = 1, Unfilled = 2, SolidSlab = 3 }

public enum eDiaphragmOption { Disconnect = 1, FromShellObject = 2, DefinedDiaphragm = 3 }

public enum eFrameDesignOrientation { Column = 1, Beam = 2, Brace = 3, Null = 4, Other = 5 }

public enum eFramePropType { I = 1, Channel = 2, T = 3, Angle = 4, DblAngle = 5, Box = 6, Pipe = 7, Rectangular = 8, Circle = 9, General = 10, DbChannel = 11, Auto = 12, SD = 13, Variable = 14, Joist = 15, Bridge = 16, Cold_C = 17, Cold_2C = 18, Cold_Z = 19, Cold_L = 20, Cold_2L = 21, Cold_Hat = 22, BuiltupICoverplate = 23, PCCGirderI = 24, PCCGirderU = 25, BuiltupIHybrid = 26, BuiltupUHybrid = 27, Concrete_L = 28, FilledTube = 29, FilledPipe = 30, EncasedRectangle = 31, EncasedCircle = 32, BucklingRestrainedBrace = 33, CoreBrace_BRB = 34, ConcreteTee = 35, ConcreteBox = 36, ConcretePipe = 37, ConcreteCross = 38, SteelPlate = 39, SteelRod = 40, PCCGirderSuperT = 41, Cold_Box = 42, Cold_I = 43, Cold_Pipe = 44, Cold_T = 45, Trapezoidal = 46, PCCGirderBox = 47 }

public enum eItemType { Objects = 0, Group = 1, SelectedObjects = 2 }

public enum eItemTypeElm { ObjectElm = 0, Element = 1, GroupElm = 2, SelectionElm = 3 }

public enum eLoadCaseType { LinearStatic = 1, NonlinearStatic = 2, Modal = 3, ResponseSpectrum = 4, LinearHistory = 5, NonlinearHistory = 6, LinearDynamic = 7, NonlinearDynamic = 8, MovingLoad = 9, Buckling = 10, SteadyState = 11, PowerSpectralDensity = 12, LinearStaticMultiStep = 13, HyperStatic = 14 }

public enum eLoadPatternType { Dead = 1, SuperDead = 2, Live = 3, ReduceLive = 4, Quake = 5, Wind = 6, Snow = 7, Other = 8, Move = 9, Temperature = 10, Rooflive = 11, Notional = 12, PatternLive = 13, Wave = 14, Braking = 15, Centrifugal = 16, Friction = 17, Ice = 18, WindOnLiveLoad = 19, HorizontalEarthPressure = 20, VerticalEarthPressure = 21, EarthSurcharge = 22, DownDrag = 23, VehicleCollision = 24, VesselCollision = 25, TemperatureGradient = 26, Settlement = 27, Shrinkage = 28, Creep = 29, WaterloadPressure = 30, LiveLoadSurcharge = 31, LockedInForces = 32, PedestrianLL = 33, Prestress = 34, Hyperstatic = 35, Bouyancy = 36, StreamFlow = 37, Impact = 38, Construction = 39, DeadWearing = 40, DeadWater = 41, DeadManufacture = 42, EarthHydrostatic = 43, PassiveEarthPressure = 44, ActiveEarthPressure = 45, PedestrianLLReduced = 46, SnowHighAltitude = 47, EuroLm1Char = 48, EuroLm1Freq = 49, EuroLm2 = 50, EuroLm3 = 51, EuroLm4 = 52, SeaState = 53, Permit = 54, MoveFatigue = 55, MoveFatiguePermit = 56, MoveDeflection = 57, MoveTrain = 58, PrestressTransfer = 59, PatternAuto = 60, QuakeDrift = 61, QuakeVerticalOnly = 62 }

public enum eMatType { Steel = 1, Concrete = 2, NoDesign = 3, Aluminum = 4, ColdFormed = 5, Rebar = 6, Tendon = 7, Masonry = 8, Soil = 9 }

public enum eShellType { ShellThin = 1, ShellThick = 2, Membrane = 3, PlateThin_DO_NOT_USE = 4, PlateThick_DO_NOT_USE = 5, Layered = 6 }

public enum eSlabType { Slab = 0, Drop = 1, Stiff_DO_NOT_USE = 2, Ribbed = 3, Waffle = 4, Mat = 5, Footing = 6 }

public enum eUnits { lb_in_F = 1, lb_ft_F = 2, kip_in_F = 3, kip_ft_F = 4, kN_mm_C = 5, kN_m_C = 6, kgf_mm_C = 7, kgf_m_C = 8, N_mm_C = 9, N_m_C = 10, Ton_mm_C = 11, Ton_m_C = 12, kN_cm_C = 13, kgf_cm_C = 14, N_cm_C = 15, Ton_cm_C = 16 }

public enum eWallPropType { Specified = 1, AutoSelectList = 2 }
