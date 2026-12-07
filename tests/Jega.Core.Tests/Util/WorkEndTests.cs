using Jega.Core;

namespace Jega.Core.Tests;

public class WorkEndTests
{
    [Fact]
    public void AFailureIsNotACancel()
    {
        Assert.Equal(WorkEnd.Failed, WorkEnds.Of(new InvalidOperationException(), cancelled: false));
        // A cancel nobody asked for, as a timeout gives, comes back every time too.
        Assert.Equal(WorkEnd.Failed, WorkEnds.Of(new TaskCanceledException(), cancelled: false));
    }

    [Fact]
    public void WhatTheUserCancelledIsCancelledWhateverItThrew()
    {
        Assert.Equal(WorkEnd.Cancelled, WorkEnds.Of(new OperationCanceledException(), cancelled: true));
        Assert.Equal(WorkEnd.Cancelled, WorkEnds.Of(new InvalidOperationException(), cancelled: true));
        Assert.Equal(WorkEnd.Cancelled, WorkEnds.Of(null, cancelled: true));
    }

    [Fact]
    public void NothingThrownIsDone() => Assert.Equal(WorkEnd.Done, WorkEnds.Of(null, cancelled: false));
}
